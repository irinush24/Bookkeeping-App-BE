using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

public class BookGenreTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<(HttpClient Admin, int[] Ids)> AdminWithGenresAsync(params string[] names)
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var ids = new List<int>();
        foreach (var name in names)
        {
            var response = await admin.PostAsJsonAsync("/api/genres", new { name });
            ids.Add((await response.Content.ReadFromJsonAsync<GenreModel>())!.Id);
        }
        return (admin, ids.ToArray());
    }

    private static object Book(string title, int[]? genreIds) =>
        new { title, author = "Someone", price = 10m, stock = 1, genreIds };

    [Fact]
    public async Task Book_lists_its_genres_by_name()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance", "Classics");

        var response = await admin.PostAsJsonAsync("/api/books", Book("Emma", ids));

        var book = (await response.Content.ReadFromJsonAsync<BookModel>())!;
        Assert.Equal(["Classics", "Romance"], book.Genres.Select(g => g.Name));
        Assert.Equal(["classics", "romance"], book.Genres.Select(g => g.Slug));
    }

    [Fact]
    public async Task Book_without_genres_has_an_empty_list()
    {
        var (admin, _) = await AdminWithGenresAsync();

        var response = await admin.PostAsJsonAsync("/api/books", Book("Emma", null));

        Assert.Empty((await response.Content.ReadFromJsonAsync<BookModel>())!.Genres);
    }

    [Fact]
    public async Task Duplicate_ids_are_ignored()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance");

        var response = await admin.PostAsJsonAsync("/api/books", Book("Emma", [ids[0], ids[0]]));

        Assert.Single((await response.Content.ReadFromJsonAsync<BookModel>())!.Genres);
    }

    [Fact]
    public async Task Unknown_genre_is_400()
    {
        var (admin, _) = await AdminWithGenresAsync();

        var response = await admin.PostAsJsonAsync("/api/books", Book("Emma", [999]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task More_than_five_genres_is_400()
    {
        var (admin, ids) = await AdminWithGenresAsync("A1", "A2", "A3", "A4", "A5", "A6");

        var response = await admin.PostAsJsonAsync("/api/books", Book("Emma", ids));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_replaces_genres_and_can_resend_the_same_ones()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance", "Classics", "Satire");
        var created = await (await admin.PostAsJsonAsync("/api/books", Book("Emma", [ids[0], ids[1]])))
            .Content.ReadFromJsonAsync<BookModel>();

        var replaced = await admin.PutAsJsonAsync($"/api/books/{created!.Id}", Book("Emma", [ids[1], ids[2]]));
        var again = await admin.PutAsJsonAsync($"/api/books/{created.Id}", Book("Emma", [ids[1], ids[2]]));

        Assert.Equal(["Classics", "Satire"], (await replaced.Content.ReadFromJsonAsync<BookModel>())!.Genres.Select(g => g.Name));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var stored = await admin.GetFromJsonAsync<BookModel>($"/api/books/{created.Id}");
        Assert.Equal(["Classics", "Satire"], stored!.Genres.Select(g => g.Name));
    }

    [Fact]
    public async Task List_filters_by_genre_slug()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance", "Horror");
        await admin.PostAsJsonAsync("/api/books", Book("Emma", [ids[0]]));
        await admin.PostAsJsonAsync("/api/books", Book("Dracula", [ids[1]]));
        await admin.PostAsJsonAsync("/api/books", Book("Persuasion", [ids[0], ids[1]]));

        var romance = await admin.GetFromJsonAsync<BookPage>("/api/books?genre=romance");
        var unknown = await admin.GetFromJsonAsync<BookPage>("/api/books?genre=westerns");

        Assert.Equal(["Emma", "Persuasion"], romance!.Items.Select(b => b.Title));
        Assert.Equal(2, romance.TotalCount);
        Assert.Empty(unknown!.Items);
    }

    [Fact]
    public async Task Search_matches_part_of_a_genre_name()
    {
        var (admin, ids) = await AdminWithGenresAsync("Gothic & Horror", "Romance");
        await admin.PostAsJsonAsync("/api/books", Book("Dracula", [ids[0]]));
        await admin.PostAsJsonAsync("/api/books", Book("Emma", [ids[1]]));
        await admin.PostAsJsonAsync("/api/books", Book("Jane Eyre", [ids[0], ids[1]]));

        var found = await admin.GetFromJsonAsync<BookPage>("/api/books?search=GOTH");

        // Jane Eyre matches once even though only one of its two genres matches
        Assert.Equal(["Dracula", "Jane Eyre"], found!.Items.Select(b => b.Title));
        Assert.Equal(2, found.TotalCount);
    }

    [Fact]
    public async Task Search_and_genre_filter_combine()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance", "Classics");
        await admin.PostAsJsonAsync("/api/books", Book("Jane Eyre", [ids[0], ids[1]]));
        await admin.PostAsJsonAsync("/api/books", Book("Emma", [ids[0]]));
        await admin.PostAsJsonAsync("/api/books", Book("Moby-Dick", [ids[1]]));

        var found = await admin.GetFromJsonAsync<BookPage>("/api/books?search=classic&genre=romance");

        Assert.Equal(["Jane Eyre"], found!.Items.Select(b => b.Title));
    }

    [Fact]
    public async Task Restock_still_returns_genres()
    {
        var (admin, ids) = await AdminWithGenresAsync("Romance");
        var created = await (await admin.PostAsJsonAsync("/api/books", Book("Emma", ids)))
            .Content.ReadFromJsonAsync<BookModel>();

        var response = await admin.PostAsJsonAsync($"/api/books/{created!.Id}/restock", new { quantity = 2 });

        Assert.Equal(["Romance"], (await response.Content.ReadFromJsonAsync<BookModel>())!.Genres.Select(g => g.Name));
    }
}
