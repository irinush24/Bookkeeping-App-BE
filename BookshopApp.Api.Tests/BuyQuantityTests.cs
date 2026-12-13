using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class BuyQuantityTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("admin", admin: true);

    private static Task<HttpResponseMessage> AskAsync(HttpClient client, int bookId, string type, int? quantity) =>
        client.PostAsJsonAsync("/api/requests", new { bookId, type, quantity });

    private async Task<RequestModel> BuyAsync(HttpClient customer, int bookId, int quantity)
    {
        var created = await AskAsync(customer, bookId, "Buy", quantity);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = (await created.Content.ReadFromJsonAsync<RequestModel>())!;
        var approved = await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        return (await approved.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Quantity_defaults_to_one()
    {
        var bookId = await _factory.AddBookAsync(stock: 5);
        var ana = await _factory.SignedInClientAsync("ana");

        var response = await AskAsync(ana, bookId, "Buy", null);

        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<RequestModel>())!.Quantity);
    }

    [Fact]
    public async Task Buying_three_copies_takes_three_from_stock_and_totals_the_price()
    {
        var bookId = await _factory.AddBookAsync(stock: 5, price: 12.5m);
        var ana = await _factory.SignedInClientAsync("ana");

        var purchase = await BuyAsync(ana, bookId, 3);

        Assert.Equal(3, purchase.Quantity);
        Assert.Equal(12.5m, purchase.PurchasePrice);
        Assert.Equal(37.5m, purchase.TotalPrice);
        Assert.Equal(2, await StockAsync(bookId));
    }

    [Fact]
    public async Task Asking_for_more_than_the_stock_is_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var ana = await _factory.SignedInClientAsync("ana");

        var response = await AskAsync(ana, bookId, "Buy", 3);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Only 2", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Approval_is_409_when_stock_dropped_below_the_quantity()
    {
        var bookId = await _factory.AddBookAsync(stock: 3);
        var ana = await _factory.SignedInClientAsync("ana");
        var request = (await (await AskAsync(ana, bookId, "Buy", 3)).Content.ReadFromJsonAsync<RequestModel>())!;
        await _factory.WithDbAsync(async db =>
        {
            (await db.Books.SingleAsync(b => b.Id == bookId)).Stock = 2;
            await db.SaveChangesAsync();
        });

        var response = await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(2, await StockAsync(bookId));
    }

    [Theory]
    [InlineData("Buy", 0)]
    [InlineData("Buy", 11)]
    [InlineData("Borrow", 2)]
    public async Task Bad_quantity_is_400(string type, int quantity)
    {
        var bookId = await _factory.AddBookAsync(stock: 20);
        var ana = await _factory.SignedInClientAsync("ana");

        var response = await AskAsync(ana, bookId, type, quantity);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Borrow_reports_quantity_one_and_no_total()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var ana = await _factory.SignedInClientAsync("ana");

        var request = (await (await AskAsync(ana, bookId, "Borrow", 1)).Content.ReadFromJsonAsync<RequestModel>())!;

        Assert.Equal(1, request.Quantity);
        Assert.Null(request.TotalPrice);
    }

    [Fact]
    public async Task Refund_returns_all_copies_and_the_total()
    {
        var bookId = await _factory.AddBookAsync(stock: 5, price: 10m);
        var ana = await _factory.SignedInClientAsync("ana");
        var purchase = await BuyAsync(ana, bookId, 3);
        var refund = (await (await ana.PostAsJsonAsync("/api/refunds", new { purchaseId = purchase.Id }))
            .Content.ReadFromJsonAsync<RefundModel>())!;

        var response = await (await AdminAsync()).PostAsync($"/api/refunds/{refund.Id}/approve", null);

        Assert.Equal(30m, (await response.Content.ReadFromJsonAsync<RefundModel>())!.Amount);
        Assert.Equal(5, await StockAsync(bookId));
    }

    [Fact]
    public async Task Dashboard_counts_copies_and_totals()
    {
        var dune = await _factory.AddBookAsync("Dune", stock: 10, price: 10m);
        var emma = await _factory.AddBookAsync("Emma", stock: 10, price: 5m);
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        await BuyAsync(ana, dune, 1);
        await BuyAsync(bob, dune, 1);
        await BuyAsync(ana, emma, 4);

        var stats = await (await AdminAsync()).GetFromJsonAsync<DashboardModel>("/api/admin/stats");

        Assert.Equal(3, stats!.Period.Sales);
        Assert.Equal(6, stats.Period.CopiesSold);
        Assert.Equal(40m, stats.Period.Income);
        Assert.Equal(["Emma", "Dune"], stats.TopSellers.Select(b => b.Title));
        Assert.Equal([4, 2], stats.TopSellers.Select(b => b.Sales));
    }
}
