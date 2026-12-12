using System.Net;
using System.Net.Http.Json;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class RequestApprovalTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static async Task<RequestModel> RequestAsync(HttpClient client, int bookId, string type = "Borrow")
    {
        var response = await client.PostAsJsonAsync("/api/requests", new { bookId, type });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Customer_cannot_see_queue()
    {
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await client.GetAsync("/api/requests");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Queue_lists_pending_oldest_first()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var emma = await _factory.AddBookAsync("Emma");
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        await RequestAsync(customer, dune);
        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        var cancelled = await RequestAsync(customer, emma);
        await customer.PostAsync($"/api/requests/{cancelled.Id}/cancel", null);
        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        await RequestAsync(customer, emma, "Buy");

        var queue = await admin.GetFromJsonAsync<List<RequestModel>>("/api/requests");

        Assert.Equal(["Dune", "Emma"], queue!.Select(r => r.BookTitle));
        Assert.All(queue!, r => Assert.Equal("Pending", r.Status));
    }

    [Fact]
    public async Task Approve_borrow_creates_loan_due_in_14_days_and_lowers_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);
        _factory.Time.Advance(TimeSpan.FromHours(1));
        var now = _factory.Time.GetUtcNow().UtcDateTime;

        var response = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var approved = await response.Content.ReadFromJsonAsync<RequestModel>();
        Assert.Equal("Approved", approved!.Status);
        Assert.Equal(now, approved.DecidedAt);
        Assert.NotNull(approved.LoanId);
        Assert.Equal(1, await StockAsync(bookId));
        await _factory.WithDbAsync(async db =>
        {
            var loan = await db.Loans.Include(l => l.Request).ThenInclude(r => r.DecidedBy).SingleAsync();
            Assert.Equal(now, loan.BorrowedAt);
            Assert.Equal(now.AddDays(14), loan.DueAt);
            Assert.Equal("admin", loan.Request.DecidedBy!.GoogleId);
        });
    }

    [Fact]
    public async Task Approve_buy_saves_purchase_price()
    {
        var bookId = await _factory.AddBookAsync(price: 24.99m);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId, "Buy");

        var response = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        var approved = await response.Content.ReadFromJsonAsync<RequestModel>();
        Assert.Equal(24.99m, approved!.PurchasePrice);
        Assert.Null(approved.LoanId);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Approve_last_copy_twice_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var first = await RequestAsync(ana, bookId);
        var second = await RequestAsync(bob, bookId);

        var firstResponse = await admin.PostAsync($"/api/requests/{first.Id}/approve", null);
        var secondResponse = await admin.PostAsync($"/api/requests/{second.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Equal(0, await StockAsync(bookId));
        var bobs = await bob.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine");
        Assert.Equal("Pending", Assert.Single(bobs!).Status);
    }

    [Fact]
    public async Task Approve_already_decided_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 5);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);
        await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        var again = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);
        var reject = await admin.PostAsync($"/api/requests/{request.Id}/reject", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, reject.StatusCode);
        Assert.Equal(4, await StockAsync(bookId));
    }

    [Fact]
    public async Task Reject_sets_status_and_keeps_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);

        var response = await admin.PostAsync($"/api/requests/{request.Id}/reject", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rejected = await response.Content.ReadFromJsonAsync<RequestModel>();
        Assert.Equal("Rejected", rejected!.Status);
        Assert.NotNull(rejected.DecidedAt);
        Assert.Equal(1, await StockAsync(bookId));
    }

    // Simulates someone else deciding the request between our load and our save
    private void DecideConcurrently(int requestId, RequestStatus status) =>
        _factory.BeforeNextSave(async db =>
        {
            var request = await db.Requests.SingleAsync(r => r.Id == requestId);
            request.Status = status;
            request.Version++;
            await db.SaveChangesAsync();
        });

    private async Task<string> StatusAsync(int requestId)
    {
        var status = "";
        await _factory.WithDbAsync(async db => status = (await db.Requests.SingleAsync(r => r.Id == requestId)).Status.ToString());
        return status;
    }

    [Fact]
    public async Task Reject_racing_with_approve_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);
        DecideConcurrently(request.Id, RequestStatus.Approved);

        var response = await admin.PostAsync($"/api/requests/{request.Id}/reject", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Approved", await StatusAsync(request.Id));
    }

    [Fact]
    public async Task Cancel_racing_with_approve_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        var request = await RequestAsync(customer, bookId, "Buy");
        DecideConcurrently(request.Id, RequestStatus.Approved);

        var response = await customer.PostAsync($"/api/requests/{request.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Approved", await StatusAsync(request.Id));
    }

    [Fact]
    public async Task Approve_racing_with_reject_returns_409_and_keeps_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);
        DecideConcurrently(request.Id, RequestStatus.Rejected);

        var response = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Rejected", await StatusAsync(request.Id));
        Assert.Equal(2, await StockAsync(bookId));
        // No "no loan" check: InMemory has no transactions and keeps the Loan insert from the failed save;
        // Postgres rolls the whole save back
    }

    [Fact]
    public async Task Approve_racing_with_same_approve_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var request = await RequestAsync(customer, bookId);
        // On Postgres the loser's Loan insert can hit the unique RequestId index instead of an xmin conflict
        _factory.BeforeNextSave(async db =>
        {
            var other = await db.Requests.SingleAsync(r => r.Id == request.Id);
            other.Status = RequestStatus.Approved;
            other.Version++;
            await db.SaveChangesAsync();
            throw new DbUpdateException("duplicate key value violates unique constraint \"IX_Loans_RequestId\"");
        });

        var response = await admin.PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Customer_cannot_approve()
    {
        var bookId = await _factory.AddBookAsync();
        var customer = await _factory.SignedInClientAsync("g-1");
        var request = await RequestAsync(customer, bookId);

        var response = await customer.PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
