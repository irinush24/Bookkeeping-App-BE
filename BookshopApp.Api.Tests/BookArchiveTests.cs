using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class BookArchiveTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static async Task<RequestModel> RequestAsync(HttpClient client, int bookId, string type = "Borrow")
    {
        var response = await client.PostAsJsonAsync("/api/requests", new { bookId, type });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private static async Task<BookModel> ArchiveAsync(HttpClient admin, int bookId)
    {
        var response = await admin.PostAsync($"/api/books/{bookId}/archive", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BookModel>())!;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Archive_marks_the_book()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var book = await ArchiveAsync(admin, dune);

        Assert.True(book.IsArchived);
    }

    [Fact]
    public async Task Customer_cannot_archive()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var customer = await _factory.SignedInClientAsync("ana");

        var response = await customer.PostAsync($"/api/books/{dune}/archive", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Customers_never_see_archived_books()
    {
        var dune = await _factory.AddBookAsync("Dune");
        await _factory.AddBookAsync("Emma");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var customer = await _factory.SignedInClientAsync("ana");
        await ArchiveAsync(admin, dune);

        var list = await customer.GetFromJsonAsync<BookPage>("/api/books?includeArchived=true");
        var single = await customer.GetAsync($"/api/books/{dune}");

        Assert.Equal(["Emma"], list!.Items.Select(b => b.Title));
        Assert.Equal(1, list.TotalCount);
        Assert.Equal(HttpStatusCode.NotFound, single.StatusCode);
    }

    [Fact]
    public async Task Admins_see_archived_books_only_when_asked()
    {
        var dune = await _factory.AddBookAsync("Dune");
        await _factory.AddBookAsync("Emma");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        await ArchiveAsync(admin, dune);

        var normal = await admin.GetFromJsonAsync<BookPage>("/api/books");
        var all = await admin.GetFromJsonAsync<BookPage>("/api/books?includeArchived=true");
        var single = await admin.GetFromJsonAsync<BookModel>($"/api/books/{dune}");

        Assert.Equal(["Emma"], normal!.Items.Select(b => b.Title));
        Assert.Equal(["Dune", "Emma"], all!.Items.Select(b => b.Title));
        Assert.True(single!.IsArchived);
    }

    [Fact]
    public async Task Unarchive_brings_the_book_back()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var customer = await _factory.SignedInClientAsync("ana");
        await ArchiveAsync(admin, dune);

        var response = await admin.PostAsync($"/api/books/{dune}/unarchive", null);

        Assert.False((await response.Content.ReadFromJsonAsync<BookModel>())!.IsArchived);
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/books/{dune}")).StatusCode);
    }

    [Fact]
    public async Task Archiving_twice_is_fine()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        await ArchiveAsync(admin, dune);

        var again = await ArchiveAsync(admin, dune);

        Assert.True(again.IsArchived);
    }

    [Fact]
    public async Task Archive_unknown_book_is_404()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await admin.PostAsync("/api/books/999/archive", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Archived_book_cannot_be_requested()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var customer = await _factory.SignedInClientAsync("ana");
        await ArchiveAsync(admin, dune);

        var response = await customer.PostAsJsonAsync("/api/requests", new { bookId = dune, type = "Buy" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Archiving_rejects_pending_requests_but_keeps_other_books_and_decided_ones()
    {
        var dune = await _factory.AddBookAsync("Dune", stock: 5);
        var emma = await _factory.AddBookAsync("Emma");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var approved = await RequestAsync(ana, dune);
        await admin.PostAsync($"/api/requests/{approved.Id}/approve", null);
        var pending = await RequestAsync(bob, dune, "Buy");
        var otherBook = await RequestAsync(bob, emma);

        _factory.Time.Advance(TimeSpan.FromHours(1));
        await ArchiveAsync(admin, dune);

        var bobs = await bob.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine");
        var anas = await ana.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine");
        var rejected = bobs!.Single(r => r.Id == pending.Id);
        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, rejected.DecidedAt);
        Assert.Equal("Pending", bobs!.Single(r => r.Id == otherBook.Id).Status);
        Assert.Equal("Approved", anas!.Single(r => r.Id == approved.Id).Status);

        var adminId = 0;
        await _factory.WithDbAsync(async db => adminId = (await db.Users.SingleAsync(u => u.GoogleId == "mia")).Id);
        await _factory.WithDbAsync(async db =>
            Assert.Equal(adminId, (await db.Requests.SingleAsync(r => r.Id == pending.Id)).DecidedByUserId));
    }

    [Fact]
    public async Task Archived_book_on_loan_can_still_be_returned()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var customer = await _factory.SignedInClientAsync("ana");
        var request = await RequestAsync(customer, dune);
        var approved = await (await admin.PostAsync($"/api/requests/{request.Id}/approve", null))
            .Content.ReadFromJsonAsync<RequestModel>();
        await ArchiveAsync(admin, dune);

        (await customer.PostAsync($"/api/loans/{approved!.LoanId}/return", null)).EnsureSuccessStatusCode();

        var response = await admin.PostAsync($"/api/loans/{approved.LoanId}/accept-return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await StockAsync(dune));
    }

    [Fact]
    public async Task Request_approved_after_its_book_was_archived_is_409()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);
        var customer = await _factory.SignedInClientAsync("ana");
        var request = await RequestAsync(customer, dune);
        // Archived directly, as if it happened between loading and approving, so the request is still pending
        await _factory.WithDbAsync(async db =>
        {
            (await db.Books.SingleAsync(b => b.Id == dune)).IsArchived = true;
            await db.SaveChangesAsync();
        });

        var response = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await StockAsync(dune));
    }
}
