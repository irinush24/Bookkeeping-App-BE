using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

public class BookEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static object NewBook(string title = "Dune", string? isbn = null, int stock = 3) =>
        new { title, author = "Frank Herbert", isbn, price = 12.5m, stock };

    [Fact]
    public async Task Anonymous_cannot_list_books()
    {
        var response = await _factory.CreateHttpsClient().GetAsync("/api/books");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customer_can_list_and_search_books()
    {
        await _factory.AddBookAsync("Dune");
        await _factory.AddBookAsync("Emma");
        var client = await _factory.SignedInClientAsync("g-1");

        var all = await client.GetFromJsonAsync<List<BookModel>>("/api/books");
        var found = await client.GetFromJsonAsync<List<BookModel>>("/api/books?search=dun");

        Assert.Equal(2, all!.Count);
        Assert.Equal("Dune", Assert.Single(found!).Title);
    }

    [Fact]
    public async Task Get_unknown_book_returns_404()
    {
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await client.GetAsync("/api/books/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Customer_cannot_create_book()
    {
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await client.PostAsJsonAsync("/api/books", NewBook());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_creates_and_updates_book()
    {
        var admin = await _factory.SignedInClientAsync("admin", admin: true);

        var created = await admin.PostAsJsonAsync("/api/books", NewBook(stock: 3));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var book = await created.Content.ReadFromJsonAsync<BookModel>();

        var updated = await admin.PutAsJsonAsync($"/api/books/{book!.Id}", NewBook("Dune Messiah", stock: 99));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await updated.Content.ReadFromJsonAsync<BookModel>();

        Assert.Equal("Dune Messiah", after!.Title);
        Assert.Equal(3, after.Stock);
    }

    [Fact]
    public async Task Create_book_with_missing_title_returns_400()
    {
        var admin = await _factory.SignedInClientAsync("admin", admin: true);

        var response = await admin.PostAsJsonAsync("/api/books", new { author = "Frank Herbert", price = 1m, stock = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Duplicate_isbn_returns_409()
    {
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        await admin.PostAsJsonAsync("/api/books", NewBook(isbn: "978-0441013593"));

        var response = await admin.PostAsJsonAsync("/api/books", NewBook("Other", isbn: "978-0441013593"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Admin_restock_adds_to_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var admin = await _factory.SignedInClientAsync("admin", admin: true);

        var response = await admin.PostAsJsonAsync($"/api/books/{bookId}/restock", new { quantity = 5 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(6, (await response.Content.ReadFromJsonAsync<BookModel>())!.Stock);
    }

    [Fact]
    public async Task Restock_quantity_zero_returns_400()
    {
        var bookId = await _factory.AddBookAsync();
        var admin = await _factory.SignedInClientAsync("admin", admin: true);

        var response = await admin.PostAsJsonAsync($"/api/books/{bookId}/restock", new { quantity = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
