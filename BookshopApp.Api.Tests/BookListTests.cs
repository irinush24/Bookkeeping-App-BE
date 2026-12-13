using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

// The JSON shape the frontend will read from GET /api/books.
public record BookPage(List<BookModel> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public class BookListTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<BookPage> ListAsync(string query = "")
    {
        var client = await _factory.SignedInClientAsync("ana");
        return (await client.GetFromJsonAsync<BookPage>("/api/books" + query))!;
    }

    [Fact]
    public async Task Default_page_describes_itself()
    {
        await _factory.AddBookAsync("Dune");

        var page = await ListAsync();

        Assert.Equal(1, page.Page);
        Assert.Equal(20, page.PageSize);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal("Dune", Assert.Single(page.Items).Title);
    }

    [Fact]
    public async Task Second_page_has_the_next_books()
    {
        for (var i = 1; i <= 25; i++)
            await _factory.AddBookAsync($"Book {i:00}");

        var page = await ListAsync("?page=2&pageSize=10");

        Assert.Equal(25, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(Enumerable.Range(11, 10).Select(i => $"Book {i:00}"), page.Items.Select(b => b.Title));
    }

    [Fact]
    public async Task Page_past_the_end_is_empty()
    {
        await _factory.AddBookAsync("Dune");

        var page = await ListAsync("?page=5");

        Assert.Empty(page.Items);
        Assert.Equal(1, page.TotalCount);
    }

    [Theory]
    [InlineData("title", new[] { "Arda", "Bree", "Cair" })]
    [InlineData("author", new[] { "Cair", "Bree", "Arda" })]
    [InlineData("price", new[] { "Bree", "Arda", "Cair" })]
    [InlineData("price_desc", new[] { "Cair", "Arda", "Bree" })]
    [InlineData("newest", new[] { "Arda", "Cair", "Bree" })]
    public async Task Sorts(string sort, string[] expected)
    {
        await AddAsync("Arda", "Zed", 20m, new DateTime(2026, 3, 1));
        await AddAsync("Bree", "Yan", 10m, new DateTime(2026, 1, 1));
        await AddAsync("Cair", "Abe", 30m, new DateTime(2026, 2, 1));

        var page = await ListAsync($"?sort={sort}");

        Assert.Equal(expected, page.Items.Select(b => b.Title));
    }

    [Fact]
    public async Task Ties_keep_a_stable_order()
    {
        var first = await _factory.AddBookAsync("Same", price: 5m);
        var second = await _factory.AddBookAsync("Same", price: 5m);

        var page = await ListAsync("?sort=price");

        Assert.Equal([first, second], page.Items.Select(b => b.Id));
    }

    [Theory]
    [InlineData("?pageSize=101")]
    [InlineData("?pageSize=0")]
    [InlineData("?page=0")]
    [InlineData("?sort=rating")]
    [InlineData("?page=abc")]
    public async Task Bad_paging_is_400(string query)
    {
        var client = await _factory.SignedInClientAsync("ana");

        var response = await client.GetAsync("/api/books" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task AddAsync(string title, string author, decimal price, DateTime createdAt)
    {
        var id = await _factory.AddBookAsync(title, price: price);
        await _factory.WithDbAsync(async db =>
        {
            var book = await db.Books.SingleAsync(b => b.Id == id);
            book.Author = author;
            book.CreatedAt = DateTime.SpecifyKind(createdAt, DateTimeKind.Utc);
            await db.SaveChangesAsync();
        });
    }
}
