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
    public async Task Existing_books_mean_nothing_is_added()
    {
        _db.Books.Add(new Book { Title = "Mine", Author = "Me", Price = 1, Stock = 1 });
        await _db.SaveChangesAsync();

        var added = await SampleData.SeedBooksAsync(_db, Now);

        Assert.Equal(0, added);
        Assert.Equal(1, await _db.Books.CountAsync());
    }
}
