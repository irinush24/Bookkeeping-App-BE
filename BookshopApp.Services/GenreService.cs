using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class GenreService(BookshopDbContext db, TimeProvider time) : IGenreService
{
    public async Task<IReadOnlyList<GenreModel>> ListAsync() =>
        await Project(db.Genres.OrderBy(g => g.Name).ThenBy(g => g.Id)).ToListAsync();

    public async Task<GenreModel> GetAsync(string slug)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        return await Project(db.Genres.Where(g => g.Slug == normalized)).SingleOrDefaultAsync()
               ?? throw new NotFoundException("Genre not found");
    }

    public async Task<GenreModel> CreateAsync(GenreInput input)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var genre = new Genre { CreatedAt = now };
        await ApplyAsync(genre, input, now);

        db.Genres.Add(genre);
        await SaveAsync(genre);

        return ToModel(genre, bookCount: 0);
    }

    public async Task<GenreModel> UpdateAsync(int id, GenreInput input)
    {
        var genre = await FindAsync(id);
        await ApplyAsync(genre, input, time.GetUtcNow().UtcDateTime);

        await SaveAsync(genre);

        return await Project(db.Genres.Where(g => g.Id == id)).SingleAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var genre = await FindAsync(id);

        if (await db.BookGenres.AnyAsync(bg => bg.GenreId == id))
            throw new ConflictException("This genre is still used by books; remove it from them first");

        db.Genres.Remove(genre);
        await db.SaveChangesAsync();
    }

    private async Task ApplyAsync(Genre genre, GenreInput input, DateTime now)
    {
        var name = input.Name.Trim();
        var slug = Genre.ToSlug(name);

        if (slug.Length == 0)
            throw new BadRequestException("A genre name needs at least one letter or digit");

        var lowerName = name.ToLower();
        if (await db.Genres.AnyAsync(g => g.Id != genre.Id && (g.Name.ToLower() == lowerName || g.Slug == slug)))
            throw new ConflictException("A genre with this name already exists");

        genre.Name = name;
        genre.Slug = slug;
        genre.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        genre.UpdatedAt = now;
    }

    // Two admins creating the same genre at once: the unique Slug index stops the second one
    private async Task SaveAsync(Genre genre)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            db.Entry(genre).State = EntityState.Detached;
            if (await db.Genres.AnyAsync(g => g.Id != genre.Id && g.Slug == genre.Slug))
                throw new ConflictException("A genre with this name already exists");
            throw;
        }
    }

    private async Task<Genre> FindAsync(int id) =>
        await db.Genres.FindAsync(id) ?? throw new NotFoundException("Genre not found");

    private static IQueryable<GenreModel> Project(IQueryable<Genre> genres) =>
        genres.Select(g => new GenreModel(g.Id, g.Name, g.Slug, g.Description,
            g.BookGenres.Count(bg => !bg.Book.IsArchived)));

    private static GenreModel ToModel(Genre g, int bookCount) => new(g.Id, g.Name, g.Slug, g.Description, bookCount);
}
