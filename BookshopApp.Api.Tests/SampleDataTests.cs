using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class SampleDataTests
{
    private readonly BookshopDbContext _db = new(new DbContextOptionsBuilder<BookshopDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Empty_database_gets_a_stocked_catalog()
    {
        var added = await SampleData.SeedBooksAsync(_db, Now);

        var books = await _db.Books.ToListAsync();
        Assert.True(added >= 8);
        Assert.Equal(added, books.Count);
        Assert.All(books, b =>
        {
            Assert.False(string.IsNullOrWhiteSpace(b.Title));
            Assert.False(string.IsNullOrWhiteSpace(b.Author));
            Assert.True(b.Price > 0);
            Assert.True(b.Stock > 0);
            Assert.Equal(Now, b.CreatedAt);
        });
        Assert.Equal(books.Count, books.Select(b => b.Isbn).Distinct().Count());
    }

    [Fact]
    public async Task Sample_books_come_with_genres()
    {
        await SampleData.SeedBooksAsync(_db, Now);

        Assert.Equal(6, await _db.Genres.CountAsync());
        Assert.True(await _db.Books.AllAsync(b => b.BookGenres.Any()));
        Assert.True(await _db.Genres.AllAsync(g => g.BookGenres.Any()));
    }

    [Fact]
    public async Task Sample_books_seeded_before_genres_existed_get_genres()
    {
        await SampleData.SeedBooksAsync(_db, Now);
        _db.BookGenres.RemoveRange(_db.BookGenres);
        _db.Genres.RemoveRange(_db.Genres);
        await _db.SaveChangesAsync();

        var added = await SampleData.SeedBooksAsync(_db, Now);

        Assert.Equal(0, added);
        Assert.Equal(6, await _db.Genres.CountAsync());
        Assert.True(await _db.Books.AllAsync(b => b.BookGenres.Any()));
    }

    [Fact]
    public async Task Existing_genres_are_left_alone()
    {
        _db.Genres.Add(new Genre { Name = "Mine", Slug = "mine" });
        await _db.SaveChangesAsync();

        await SampleData.SeedBooksAsync(_db, Now);

        Assert.Equal("Mine", (await _db.Genres.SingleAsync()).Name);
    }

    [Fact]
    public async Task Existing_books_mean_nothing_is_added()
    {
        _db.Books.Add(new Book { Title = "Mine", Author = "Me", Price = 1, Stock = 1 });
        await _db.SaveChangesAsync();

        var added = await SampleData.SeedBooksAsync(_db, Now);

        Assert.Equal(0, added);
        Assert.Equal(1, await _db.Books.CountAsync());
    }
}
