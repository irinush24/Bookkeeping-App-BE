using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class BookService(BookshopDbContext db) : IBookService
{
    private const int MaxStockAttempts = 3;

    public async Task<IReadOnlyList<BookModel>> SearchAsync(string? search)
    {
        var query = db.Books.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLower();
            query = query.Where(b => b.Title.ToLower().Contains(text) || b.Author.ToLower().Contains(text));
        }

        var books = await query.OrderBy(b => b.Title).ToListAsync();
        return books.Select(ToModel).ToList();
    }

    public async Task<BookModel> GetAsync(int id) => ToModel(await FindAsync(id));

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
        await db.Books.FindAsync(id) ?? throw new NotFoundException("Book not found");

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
    }

    private static BookModel ToModel(Book book) =>
        new(book.Id, book.Title, book.Author, book.Isbn, book.Description, book.CoverUrl, book.Price, book.Stock);
}
