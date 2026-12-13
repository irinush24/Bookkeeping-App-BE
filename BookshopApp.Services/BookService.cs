using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class BookService(BookshopDbContext db, TimeProvider time, INotifications notifications) : IBookService
{
    private const int MaxStockAttempts = 3;
    private const int MaxGenresPerBook = 5;

    public async Task<PagedResult<BookModel>> SearchAsync(BookSearch search, bool isAdmin)
    {
        var query = WithGenres().AsNoTracking();

        if (!(isAdmin && search.IncludeArchived))
            query = query.Where(b => !b.IsArchived);

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var text = search.Search.Trim().ToLower();
            query = query.Where(b => b.Title.ToLower().Contains(text) ||
                                     b.Author.ToLower().Contains(text) ||
                                     b.BookGenres.Any(bg => bg.Genre.Name.ToLower().Contains(text)));
        }

        if (!string.IsNullOrWhiteSpace(search.Genre))
        {
            var slug = search.Genre.Trim().ToLowerInvariant();
            query = query.Where(b => b.BookGenres.Any(bg => bg.Genre.Slug == slug));
        }

        // Ties are broken by Id so pages never repeat or skip a book
        query = search.Sort switch
        {
            BookSearch.SortAuthor => query.OrderBy(b => b.Author).ThenBy(b => b.Id),
            BookSearch.SortPrice => query.OrderBy(b => b.Price).ThenBy(b => b.Id),
            BookSearch.SortPriceDesc => query.OrderByDescending(b => b.Price).ThenBy(b => b.Id),
            BookSearch.SortNewest => query.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id),
            _ => query.OrderBy(b => b.Title).ThenBy(b => b.Id)
        };

        var total = await query.CountAsync();
        var books = await query
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync();

        return new PagedResult<BookModel>(books.Select(ToModel).ToList(), search.Page, search.PageSize, total);
    }

    public async Task<BookModel> GetAsync(int id, bool isAdmin)
    {
        var book = await FindAsync(id);

        if (book.IsArchived && !isAdmin)
            throw new NotFoundException("Book not found");

        return ToModel(book);
    }

    public async Task<BookModel> CreateAsync(BookInput input)
    {
        var book = new Book { Stock = input.Stock };
        await ApplyAsync(book, input);

        db.Books.Add(book);
        await db.SaveChangesAsync();

        return ToModel(book);
    }

    public async Task<BookModel> UpdateAsync(int id, BookInput input)
    {
        var book = await FindAsync(id);
        await ApplyAsync(book, input);

        await db.SaveChangesAsync();

        return ToModel(book);
    }

    public Task<BookModel> RestockAsync(int id, int quantity) => ChangeStockAsync(id, quantity);

    public async Task<BookModel> ArchiveAsync(int adminId, int bookId)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Start clean each attempt so the book and its requests are read fresh
            db.ChangeTracker.Clear();

            var book = await FindAsync(bookId);
            book.IsArchived = true;

            var now = time.GetUtcNow().UtcDateTime;
            var pending = await db.Requests
                .Include(r => r.User)
                .Where(r => r.BookId == bookId && r.Status == RequestStatus.Pending)
                .ToListAsync();
            foreach (var request in pending)
            {
                request.Status = RequestStatus.Rejected;
                request.DecidedAt = now;
                request.DecidedByUserId = adminId;
            }

            try
            {
                await db.SaveChangesAsync();
                foreach (var request in pending)
                    notifications.RequestRejected(request, bookArchived: true);
                return ToModel(book);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxStockAttempts)
            {
                // A request was decided or the stock changed meanwhile; try again with fresh values
            }
        }
    }

    public async Task<BookModel> UnarchiveAsync(int bookId)
    {
        var book = await FindAsync(bookId);
        book.IsArchived = false;
        await db.SaveChangesAsync();
        return ToModel(book);
    }

    public async Task DeleteAsync(int bookId)
    {
        const string InUse = "This book has orders or loans; archive it instead";

        var book = await FindAsync(bookId);
        if (await db.Requests.AnyAsync(r => r.BookId == bookId))
            throw new ConflictException(InUse);

        // Genre links go with the book; the genres themselves stay
        db.BookGenres.RemoveRange(book.BookGenres);
        db.Books.Remove(book);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // A request was made for the book at the same moment and its foreign key blocked the delete
            throw new ConflictException(InUse);
        }
    }

    public async Task<BookModel> ChangeStockAsync(int bookId, int delta, Func<Task>? recheck = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Reload so the check runs against the latest stock, not a copy loaded earlier
            var book = await FindAsync(bookId);
            var entry = db.Entry(book);
            await entry.ReloadAsync();
            if (entry.State == EntityState.Detached)
                throw new NotFoundException("Book not found");

            if (book.Stock + delta < 0)
                throw new ConflictException("Out of stock");

            if (recheck is not null)
                await recheck();

            book.Stock += delta;

            try
            {
                await db.SaveChangesAsync();
                return ToModel(book);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxStockAttempts)
            {
                // Someone else changed this book; try again with fresh values
            }
        }
    }

    private async Task<Book> FindAsync(int id) =>
        await WithGenres().SingleOrDefaultAsync(b => b.Id == id) ?? throw new NotFoundException("Book not found");

    private IQueryable<Book> WithGenres() => db.Books.Include(b => b.BookGenres).ThenInclude(bg => bg.Genre);

    private async Task ApplyAsync(Book book, BookInput input)
    {
        var isbn = string.IsNullOrWhiteSpace(input.Isbn) ? null : input.Isbn.Trim();

        if (isbn is not null && await db.Books.AnyAsync(b => b.Isbn == isbn && b.Id != book.Id))
            throw new ConflictException("A book with this ISBN already exists");

        book.Title = input.Title.Trim();
        book.Author = input.Author.Trim();
        book.Isbn = isbn;
        book.Description = input.Description;
        book.CoverUrl = input.CoverUrl;
        book.Price = input.Price;

        await SetGenresAsync(book, input.GenreIds ?? []);
    }

    // Changes only the links that differ, so re-sending the same genres doesn't re-insert existing keys
    private async Task SetGenresAsync(Book book, int[] genreIds)
    {
        var ids = genreIds.Distinct().ToList();

        if (ids.Count > MaxGenresPerBook)
            throw new BadRequestException($"A book can have at most {MaxGenresPerBook} genres");

        // Loaded as tracked entities so the new links get their Genre filled in for the response
        var genres = await db.Genres.Where(g => ids.Contains(g.Id)).ToListAsync();
        if (genres.Count != ids.Count)
            throw new BadRequestException("Unknown genre: " + string.Join(", ", ids.Except(genres.Select(g => g.Id))));

        foreach (var link in book.BookGenres.Where(bg => !ids.Contains(bg.GenreId)).ToList())
            book.BookGenres.Remove(link);

        foreach (var genre in genres.Where(g => book.BookGenres.All(bg => bg.GenreId != g.Id)))
            book.BookGenres.Add(new BookGenre { Book = book, Genre = genre });
    }

    private static BookModel ToModel(Book book) =>
        new(book.Id, book.Title, book.Author, book.Isbn, book.Description, book.CoverUrl, book.Price, book.Stock, book.IsArchived,
            book.BookGenres
                .Select(bg => new BookGenreModel(bg.Genre.Id, bg.Genre.Name, bg.Genre.Slug))
                .OrderBy(g => g.Name)
                .ToList());
}
