using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

public class GenreEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static async Task<GenreModel> CreateAsync(HttpClient admin, string name, string? description = null)
    {
        var response = await admin.PostAsJsonAsync("/api/genres", new { name, description });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GenreModel>())!;
    }

    private static async Task<BookModel> CreateBookAsync(HttpClient admin, string title, params int[] genreIds)
    {
        var response = await admin.PostAsJsonAsync("/api/books",
            new { title, author = "Someone", price = 10m, stock = 1, genreIds });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BookModel>())!;
    }

    [Fact]
    public async Task Create_builds_slug_from_name()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var genre = await CreateAsync(admin, " Science Fiction ", "Spaceships and such");

        Assert.Equal("Science Fiction", genre.Name);
        Assert.Equal("science-fiction", genre.Slug);
        Assert.Equal("Spaceships and such", genre.Description);
        Assert.Equal(0, genre.BookCount);
    }

    [Fact]
    public async Task Customer_cannot_create()
    {
        var customer = await _factory.SignedInClientAsync("ana");

        var response = await customer.PostAsJsonAsync("/api/genres", new { name = "Horror" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("HORROR")]
    [InlineData("horror!")]
    public async Task Same_name_or_slug_is_409(string name)
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        await CreateAsync(admin, "Horror");

        var response = await admin.PostAsJsonAsync("/api/genres", new { name });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("!!!")]
    [InlineData("This name is far too long to be a sensible genre name ok")]
    public async Task Bad_name_is_400(string name)
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await admin.PostAsJsonAsync("/api/genres", new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_is_ordered_by_name_and_counts_visible_books()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var poetry = await CreateAsync(admin, "Poetry");
        var drama = await CreateAsync(admin, "Drama");
        await CreateBookAsync(admin, "Hamlet", drama.Id, poetry.Id);
        var archived = await CreateBookAsync(admin, "Faust", drama.Id);
        await admin.PostAsync($"/api/books/{archived.Id}/archive", null);
        var customer = await _factory.SignedInClientAsync("ana");

        var genres = await customer.GetFromJsonAsync<List<GenreModel>>("/api/genres");

        Assert.Equal(["Drama", "Poetry"], genres!.Select(g => g.Name));
        Assert.Equal([1, 1], genres!.Select(g => g.BookCount));
    }

    [Fact]
    public async Task Get_by_slug()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        await CreateAsync(admin, "Science Fiction");

        var genre = await admin.GetFromJsonAsync<GenreModel>("/api/genres/science-fiction");
        var missing = await admin.GetAsync("/api/genres/westerns");

        Assert.Equal("Science Fiction", genre!.Name);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Rename_regenerates_slug()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var genre = await CreateAsync(admin, "Sci Fi");

        var response = await admin.PutAsJsonAsync($"/api/genres/{genre.Id}", new { name = "Science Fiction", description = "New" });

        var updated = (await response.Content.ReadFromJsonAsync<GenreModel>())!;
        Assert.Equal("science-fiction", updated.Slug);
        Assert.Equal("New", updated.Description);
    }

    [Fact]
    public async Task Rename_keeping_own_name_in_other_case_is_fine()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var genre = await CreateAsync(admin, "horror");

        var response = await admin.PutAsJsonAsync($"/api/genres/{genre.Id}", new { name = "Horror" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Rename_to_another_genres_name_is_409()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        await CreateAsync(admin, "Horror");
        var drama = await CreateAsync(admin, "Drama");

        var response = await admin.PutAsJsonAsync($"/api/genres/{drama.Id}", new { name = "hORROR" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_unknown_is_404()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await admin.PutAsJsonAsync("/api/genres/999", new { name = "Horror" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_unused_genre()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var genre = await CreateAsync(admin, "Horror");

        var response = await admin.DeleteAsync($"/api/genres/{genre.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/genres/horror")).StatusCode);
    }

    [Fact]
    public async Task Delete_genre_in_use_is_409_even_by_archived_book()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var genre = await CreateAsync(admin, "Horror");
        var book = await CreateBookAsync(admin, "Dracula", genre.Id);
        await admin.PostAsync($"/api/books/{book.Id}/archive", null);

        var response = await admin.DeleteAsync($"/api/genres/{genre.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Delete_unknown_is_404()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await admin.DeleteAsync("/api/genres/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
