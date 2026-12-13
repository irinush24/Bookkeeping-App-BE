using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

public class HistoryTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<RequestModel> RequestAsync(HttpClient customer, string title, string type, bool approve = true)
    {
        var bookId = await _factory.AddBookAsync(title, price: 12.5m);
        var created = await (await customer.PostAsJsonAsync("/api/requests", new { bookId, type }))
            .Content.ReadFromJsonAsync<RequestModel>();
        if (!approve)
            return created!;
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        return (await (await admin.PostAsync($"/api/requests/{created!.Id}/approve", null))
            .Content.ReadFromJsonAsync<RequestModel>())!;
    }

    [Fact]
    public async Task Loans_can_be_filtered_by_status()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var returned = await RequestAsync(ana, "Dune", "Borrow");
        await RequestAsync(ana, "Emma", "Borrow");
        await ana.PostAsync($"/api/loans/{returned.LoanId}/return", null);

        var all = await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine");
        var active = await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine?status=active");
        var done = await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine?status=Returned");

        Assert.Equal(2, all!.Count);
        Assert.Equal(["Emma"], active!.Select(l => l.BookTitle));
        Assert.Equal(["Dune"], done!.Select(l => l.BookTitle));
    }

    [Fact]
    public async Task Purchase_history_shows_price_paid()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await RequestAsync(ana, "Dune", "Buy");
        await RequestAsync(ana, "Emma", "Borrow");
        await RequestAsync(ana, "Faust", "Buy", approve: false);

        var purchases = await ana.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine?type=Buy&status=Approved");

        var purchase = Assert.Single(purchases!);
        Assert.Equal("Dune", purchase.BookTitle);
        Assert.Equal(12.5m, purchase.PurchasePrice);
        Assert.NotNull(purchase.DecidedAt);
    }

    [Fact]
    public async Task Requests_without_filters_list_everything()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await RequestAsync(ana, "Dune", "Buy");
        await RequestAsync(ana, "Emma", "Borrow", approve: false);

        var all = await ana.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine");

        Assert.Equal(2, all!.Count);
    }

    [Theory]
    [InlineData("/api/loans/mine?status=lost")]
    [InlineData("/api/requests/mine?type=Rent")]
    [InlineData("/api/requests/mine?status=Done")]
    public async Task Unknown_filter_values_are_400(string url)
    {
        var ana = await _factory.SignedInClientAsync("ana");

        var response = await ana.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
