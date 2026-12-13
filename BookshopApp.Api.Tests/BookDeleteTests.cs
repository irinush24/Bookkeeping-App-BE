using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class BookDeleteTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("mia", admin: true);

    [Fact]
    public async Task Untouched_book_is_deleted_with_its_genre_links()
    {
        var admin = await AdminAsync();
        var genre = await (await admin.PostAsJsonAsync("/api/genres", new { name = "Classics" }))
            .Content.ReadFromJsonAsync<GenreModel>();
        var book = await (await admin.PostAsJsonAsync("/api/books",
                new { title = "Emma", author = "Jane Austen", price = 10m, stock = 1, genreIds = new[] { genre!.Id } }))
            .Content.ReadFromJsonAsync<BookModel>();

        var response = await admin.DeleteAsync($"/api/books/{book!.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _factory.WithDbAsync(async db =>
        {
            Assert.False(await db.Books.AnyAsync(b => b.Id == book.Id));
            Assert.False(await db.BookGenres.AnyAsync(bg => bg.BookId == book.Id));
            Assert.True(await db.Genres.AnyAsync(g => g.Id == genre.Id));
        });
    }

    [Fact]
    public async Task Book_that_was_ever_requested_is_409_even_if_the_request_was_cancelled()
    {
        var bookId = await _factory.AddBookAsync("Dune");
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await (await ana.PostAsJsonAsync("/api/requests", new { bookId, type = "Borrow" }))
            .Content.ReadFromJsonAsync<RequestModel>();
        await ana.PostAsync($"/api/requests/{request!.Id}/cancel", null);

        var response = await (await AdminAsync()).DeleteAsync($"/api/books/{bookId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("archive it instead", await response.Content.ReadAsStringAsync());
        await _factory.WithDbAsync(async db => Assert.True(await db.Books.AnyAsync(b => b.Id == bookId)));
    }

    [Fact]
    public async Task Unknown_book_is_404()
    {
        var response = await (await AdminAsync()).DeleteAsync("/api/books/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Customer_cannot_delete()
    {
        var bookId = await _factory.AddBookAsync("Dune");

        var response = await (await _factory.SignedInClientAsync("ana")).DeleteAsync($"/api/books/{bookId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
