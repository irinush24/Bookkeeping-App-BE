using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class RefundEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    // Signed in again on each use: the fake clock also expires the 7-day sign-in cookie
    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("admin", admin: true);
    private Task<HttpClient> AnaAsync() => _factory.SignedInClientAsync("ana");

    private async Task<RequestModel> BuyAsync(HttpClient customer, string title = "Dune", decimal price = 20m)
    {
        var bookId = await _factory.AddBookAsync(title, stock: 1, price: price);
        var created = await (await customer.PostAsJsonAsync("/api/requests", new { bookId, type = "Buy" }))
            .Content.ReadFromJsonAsync<RequestModel>();
        var approved = await (await AdminAsync()).PostAsync($"/api/requests/{created!.Id}/approve", null);
        approved.EnsureSuccessStatusCode();
        return (await approved.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private static Task<HttpResponseMessage> AskAsync(HttpClient customer, int purchaseId, string? reason = null) =>
        customer.PostAsJsonAsync("/api/refunds", new { purchaseId, reason });

    private static async Task<RefundModel> AskOkAsync(HttpClient customer, int purchaseId, string? reason = null)
    {
        var response = await AskAsync(customer, purchaseId, reason);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RefundModel>())!;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Approved_refund_puts_the_book_back_and_records_the_amount()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana, price: 24.99m);
        var refund = await AskOkAsync(ana, purchase.Id, "Wrong edition");
        Assert.Equal("Pending", refund.Status);
        Assert.Null(refund.Amount);

        var response = await (await AdminAsync()).PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var approved = (await response.Content.ReadFromJsonAsync<RefundModel>())!;
        Assert.Equal("Approved", approved.Status);
        Assert.Equal(24.99m, approved.Amount);
        Assert.Equal("Wrong edition", approved.Reason);
        Assert.Equal(1, await StockAsync(purchase.BookId));

        var purchases = await ana.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine?type=Buy");
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, Assert.Single(purchases!).RefundedAt);
    }

    [Fact]
    public async Task Refund_on_the_last_day_is_allowed()
    {
        var purchase = await BuyAsync(await AnaAsync());
        _factory.Time.Advance(TimeSpan.FromDays(14));

        var response = await AskAsync(await AnaAsync(), purchase.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Refund_after_14_days_is_409()
    {
        var purchase = await BuyAsync(await AnaAsync());
        _factory.Time.Advance(TimeSpan.FromDays(14) + TimeSpan.FromSeconds(1));

        var response = await AskAsync(await AnaAsync(), purchase.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Someone_elses_purchase_is_404()
    {
        var purchase = await BuyAsync(await AnaAsync());
        var bob = await _factory.SignedInClientAsync("bob");

        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync(bob, purchase.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync(bob, 999)).StatusCode);
    }

    [Fact]
    public async Task Only_approved_purchases_can_be_refunded()
    {
        var ana = await AnaAsync();
        var borrowBook = await _factory.AddBookAsync("Emma");
        var buyBook = await _factory.AddBookAsync("Faust");
        var borrow = await (await ana.PostAsJsonAsync("/api/requests", new { bookId = borrowBook, type = "Borrow" }))
            .Content.ReadFromJsonAsync<RequestModel>();
        var pendingBuy = await (await ana.PostAsJsonAsync("/api/requests", new { bookId = buyBook, type = "Buy" }))
            .Content.ReadFromJsonAsync<RequestModel>();

        Assert.Equal(HttpStatusCode.Conflict, (await AskAsync(ana, borrow!.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AskAsync(ana, pendingBuy!.Id)).StatusCode);
    }

    [Fact]
    public async Task Second_pending_refund_is_409()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        await AskOkAsync(ana, purchase.Id);

        Assert.Equal(HttpStatusCode.Conflict, (await AskAsync(ana, purchase.Id)).StatusCode);
    }

    [Fact]
    public async Task Refunded_purchase_cannot_be_refunded_again()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var refund = await AskOkAsync(ana, purchase.Id);
        await (await AdminAsync()).PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, (await AskAsync(ana, purchase.Id)).StatusCode);
    }

    [Fact]
    public async Task After_a_rejection_or_cancel_the_customer_can_ask_again()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var rejected = await AskOkAsync(ana, purchase.Id);
        await (await AdminAsync()).PostAsync($"/api/refunds/{rejected.Id}/reject", null);
        var cancelled = await AskOkAsync(ana, purchase.Id);
        var cancel = await ana.PostAsync($"/api/refunds/{cancelled.Id}/cancel", null);

        Assert.Equal("Cancelled", (await cancel.Content.ReadFromJsonAsync<RefundModel>())!.Status);
        Assert.Equal(HttpStatusCode.Created, (await AskAsync(ana, purchase.Id)).StatusCode);
        var mine = await ana.GetFromJsonAsync<List<RefundModel>>("/api/refunds/mine");
        Assert.Equal(["Pending", "Cancelled", "Rejected"], mine!.Select(r => r.Status));
    }

    [Fact]
    public async Task Rejecting_leaves_stock_alone()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var refund = await AskOkAsync(ana, purchase.Id);

        var response = await (await AdminAsync()).PostAsync($"/api/refunds/{refund.Id}/reject", null);

        Assert.Equal("Rejected", (await response.Content.ReadFromJsonAsync<RefundModel>())!.Status);
        Assert.Equal(0, await StockAsync(purchase.BookId));
    }

    [Fact]
    public async Task Cannot_cancel_someone_elses_or_a_decided_refund()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var refund = await AskOkAsync(ana, purchase.Id);
        var bob = await _factory.SignedInClientAsync("bob");

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/refunds/{refund.Id}/cancel", null)).StatusCode);
        await (await AdminAsync()).PostAsync($"/api/refunds/{refund.Id}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, (await ana.PostAsync($"/api/refunds/{refund.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Customer_cannot_see_the_queue_or_decide()
    {
        var ana = await AnaAsync();
        var refund = await AskOkAsync(ana, (await BuyAsync(ana)).Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/refunds")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsync($"/api/refunds/{refund.Id}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Queue_lists_pending_oldest_first()
    {
        var ana = await AnaAsync();
        var first = await AskOkAsync(ana, (await BuyAsync(ana, "Dune")).Id);
        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        var second = await AskOkAsync(ana, (await BuyAsync(ana, "Emma")).Id);
        var decided = await AskOkAsync(ana, (await BuyAsync(ana, "Faust")).Id);
        await (await AdminAsync()).PostAsync($"/api/refunds/{decided.Id}/reject", null);

        var queue = await (await AdminAsync()).GetFromJsonAsync<List<RefundModel>>("/api/refunds");
        var rejected = await (await AdminAsync()).GetFromJsonAsync<List<RefundModel>>("/api/refunds?status=Rejected");

        Assert.Equal([first.Id, second.Id], queue!.Select(r => r.Id));
        Assert.Equal("Dune", queue![0].BookTitle);
        Assert.Equal("ana", queue[0].UserName);
        Assert.Equal([decided.Id], rejected!.Select(r => r.Id));
    }

    [Fact]
    public async Task Approving_twice_is_409_and_stock_moves_once()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var refund = await AskOkAsync(ana, purchase.Id);
        var admin = await AdminAsync();
        await admin.PostAsync($"/api/refunds/{refund.Id}/approve", null);

        var again = await admin.PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await StockAsync(purchase.BookId));
    }

    [Fact]
    public async Task Another_admin_deciding_at_the_same_time_is_409_and_stock_unchanged()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var refund = await AskOkAsync(ana, purchase.Id);
        var admin = await AdminAsync();
        // Another admin rejects the refund between our checks and our save
        _factory.BeforeNextSave(async db =>
        {
            var other = await db.Refunds.SingleAsync(r => r.Id == refund.Id);
            other.Status = BookshopApp.Repository.Entities.RequestStatus.Rejected;
            other.Version++;
            await db.SaveChangesAsync();
        });

        var response = await admin.PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await StockAsync(purchase.BookId));
    }

    [Fact]
    public async Task Archived_book_can_still_be_refunded()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);
        var admin = await AdminAsync();
        await admin.PostAsync($"/api/books/{purchase.BookId}/archive", null);
        var refund = await AskOkAsync(ana, purchase.Id);

        var response = await admin.PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await StockAsync(purchase.BookId));
    }

    [Fact]
    public async Task Overlong_reason_or_missing_purchase_is_400()
    {
        var ana = await AnaAsync();
        var purchase = await BuyAsync(ana);

        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(ana, purchase.Id, new string('x', 501))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PostAsJsonAsync("/api/refunds", new { })).StatusCode);
    }
}
