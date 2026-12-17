using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class BorrowLimitTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private HttpClient? _admin;

    public void Dispose() => _factory.Dispose();

    // Signed in again on each use: the fake clock also expires the 7-day sign-in cookie
    private async Task<HttpClient> AdminAsync() => _admin = await _factory.SignedInClientAsync("admin", admin: true);

    private static Task<HttpResponseMessage> RequestAsync(HttpClient client, int bookId, string type = "Borrow") =>
        client.PostAsJsonAsync("/api/requests", new { bookId, type });

    private static async Task<RequestModel> RequestOkAsync(HttpClient client, int bookId, string type = "Borrow")
    {
        var response = await RequestAsync(client, bookId, type);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private async Task<RequestModel> BorrowAsync(HttpClient customer, string title)
    {
        var request = await RequestOkAsync(customer, await _factory.AddBookAsync(title));
        var approved = await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null);
        approved.EnsureSuccessStatusCode();
        return (await approved.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Fourth_borrow_is_409()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await BorrowAsync(ana, "Three");

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Pending_borrow_requests_count_toward_the_limit()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await RequestOkAsync(ana, await _factory.AddBookAsync("Three"));

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cancelled_and_rejected_requests_free_their_slot()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        var cancelled = await RequestOkAsync(ana, await _factory.AddBookAsync("Two"));
        var rejected = await RequestOkAsync(ana, await _factory.AddBookAsync("Three"));
        await ana.PostAsync($"/api/requests/{cancelled.Id}/cancel", null);
        await (await AdminAsync()).PostAsync($"/api/requests/{rejected.Id}/reject", null);

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Returned_books_free_their_slot()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var first = await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await BorrowAsync(ana, "Three");
        await _factory.ReturnLoanAsync(ana, first.LoanId!.Value);

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Limit_is_per_person()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await BorrowAsync(ana, "Three");

        var response = await RequestAsync(bob, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Buying_ignores_the_limit()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await BorrowAsync(ana, "Three");

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"), "Buy");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Overdue_book_blocks_new_borrows_but_not_buying()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        _factory.Time.Advance(TimeSpan.FromDays(15));
        ana = await _factory.SignedInClientAsync("ana");

        var borrow = await RequestAsync(ana, await _factory.AddBookAsync("Two"));
        var buy = await RequestAsync(ana, await _factory.AddBookAsync("Three"), "Buy");

        Assert.Equal(HttpStatusCode.Conflict, borrow.StatusCode);
        Assert.Contains("overdue", await borrow.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
    }

    [Fact]
    public async Task Returning_the_overdue_book_lifts_the_block()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var late = await BorrowAsync(ana, "One");
        _factory.Time.Advance(TimeSpan.FromDays(15));
        ana = await _factory.SignedInClientAsync("ana");
        await _factory.ReturnLoanAsync(ana, late.LoanId!.Value);

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Two"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Approving_past_the_limit_is_409_and_keeps_stock()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        var fourthBook = await _factory.AddBookAsync("Four");
        var waiting = await RequestOkAsync(ana, fourthBook);
        // A third loan slips in another way (e.g. two requests made at the same instant)
        await _factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.GoogleId == "ana");
            var book = new BookshopApp.Repository.Entities.Book { Title = "Three", Author = "X", Price = 1, Stock = 0 };
            db.Requests.Add(new BookshopApp.Repository.Entities.Request
            {
                User = user, Book = book, Type = BookshopApp.Repository.Entities.RequestType.Borrow,
                Status = BookshopApp.Repository.Entities.RequestStatus.Approved,
                Loan = new BookshopApp.Repository.Entities.Loan
                {
                    BorrowedAt = _factory.Time.GetUtcNow().UtcDateTime,
                    DueAt = _factory.Time.GetUtcNow().UtcDateTime.AddDays(14)
                }
            });
            await db.SaveChangesAsync();
        });

        var response = await (await AdminAsync()).PostAsync($"/api/requests/{waiting.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await StockAsync(fourthBook));
    }

    [Fact]
    public async Task Approving_for_someone_now_overdue_is_409()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        var secondBook = await _factory.AddBookAsync("Two");
        var waiting = await RequestOkAsync(ana, secondBook);
        _factory.Time.Advance(TimeSpan.FromDays(15));

        var response = await (await AdminAsync()).PostAsync($"/api/requests/{waiting.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await StockAsync(secondBook));
    }

    [Fact]
    public async Task Approving_a_buy_ignores_borrow_rules()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await BorrowAsync(ana, "One");
        var buyBook = await _factory.AddBookAsync("Two");
        var buy = await RequestOkAsync(ana, buyBook, "Buy");
        _factory.Time.Advance(TimeSpan.FromDays(15));

        var response = await (await AdminAsync()).PostAsync($"/api/requests/{buy.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Flagging_late_stays_overdue_until_accepted()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var late = await BorrowAsync(ana, "One");
        _factory.Time.Advance(TimeSpan.FromDays(15));
        ana = await _factory.SignedInClientAsync("ana");
        (await ana.PostAsync($"/api/loans/{late.LoanId}/return", null)).EnsureSuccessStatusCode();
        var two = await _factory.AddBookAsync("Two");

        var blocked = await RequestAsync(ana, two);
        (await (await AdminAsync()).PostAsync($"/api/loans/{late.LoanId}/accept-return", null)).EnsureSuccessStatusCode();
        var allowed = await RequestAsync(ana, two);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task Flagged_on_time_does_not_block_borrowing()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana, "One");
        _factory.Time.Advance(TimeSpan.FromDays(9));
        ana = await _factory.SignedInClientAsync("ana");
        (await ana.PostAsync($"/api/loans/{loan.LoanId}/return", null)).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromDays(10));
        ana = await _factory.SignedInClientAsync("ana");

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Two"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Pending_return_still_counts_toward_limit()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var first = await BorrowAsync(ana, "One");
        await BorrowAsync(ana, "Two");
        await BorrowAsync(ana, "Three");
        (await ana.PostAsync($"/api/loans/{first.LoanId}/return", null)).EnsureSuccessStatusCode();

        var response = await RequestAsync(ana, await _factory.AddBookAsync("Four"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
