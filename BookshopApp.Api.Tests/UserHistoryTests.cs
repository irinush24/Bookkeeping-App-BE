using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

// Admins looking at one user's loans, refunds and requests.
public class UserHistoryTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("mia", admin: true);

    private async Task<int> UserIdAsync(string googleId)
    {
        var id = 0;
        await _factory.WithDbAsync(async db => id = (await db.Users.SingleAsync(u => u.GoogleId == googleId)).Id);
        return id;
    }

    private async Task<RequestModel> ApprovedAsync(HttpClient customer, string title, string type)
    {
        var bookId = await _factory.AddBookAsync(title, price: 10m);
        var created = await (await customer.PostAsJsonAsync("/api/requests", new { bookId, type }))
            .Content.ReadFromJsonAsync<RequestModel>();
        var approved = await (await AdminAsync()).PostAsync($"/api/requests/{created!.Id}/approve", null);
        approved.EnsureSuccessStatusCode();
        return (await approved.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    [Fact]
    public async Task Admin_sees_only_that_users_loans_and_can_filter_them()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var dune = await ApprovedAsync(ana, "Dune", "Borrow");
        await ApprovedAsync(ana, "Emma", "Borrow");
        await ApprovedAsync(bob, "Ulysses", "Borrow");
        (await ana.PostAsync($"/api/loans/{dune.LoanId}/return", null)).EnsureSuccessStatusCode();
        var admin = await AdminAsync();
        var anaId = await UserIdAsync("ana");

        var all = await admin.GetFromJsonAsync<List<LoanModel>>($"/api/users/{anaId}/loans");
        var returned = await admin.GetFromJsonAsync<List<LoanModel>>($"/api/users/{anaId}/loans?status=Returned");

        Assert.Equal(["Dune", "Emma"], all!.Select(l => l.BookTitle).Order());
        Assert.Equal(["Dune"], returned!.Select(l => l.BookTitle));
    }

    [Fact]
    public async Task Admin_sees_that_users_refunds()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var anaPurchase = await ApprovedAsync(ana, "Dune", "Buy");
        var bobPurchase = await ApprovedAsync(bob, "Emma", "Buy");
        await ana.PostAsJsonAsync("/api/refunds", new { purchaseId = anaPurchase.Id });
        await bob.PostAsJsonAsync("/api/refunds", new { purchaseId = bobPurchase.Id });

        var refunds = await (await AdminAsync()).GetFromJsonAsync<List<RefundModel>>($"/api/users/{await UserIdAsync("ana")}/refunds");

        Assert.Equal(["Dune"], refunds!.Select(r => r.BookTitle));
    }

    [Fact]
    public async Task Admin_sees_that_users_requests_with_type_and_status_filters()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        await ApprovedAsync(ana, "Dune", "Buy");
        await ApprovedAsync(ana, "Emma", "Borrow");
        await ana.PostAsJsonAsync("/api/requests", new { bookId = await _factory.AddBookAsync("Ulysses"), type = "Buy" });
        var admin = await AdminAsync();
        var anaId = await UserIdAsync("ana");

        var all = await admin.GetFromJsonAsync<List<RequestModel>>($"/api/users/{anaId}/requests");
        var purchases = await admin.GetFromJsonAsync<List<RequestModel>>($"/api/users/{anaId}/requests?type=Buy&status=Approved");

        Assert.Equal(3, all!.Count);
        Assert.Equal(["Dune"], purchases!.Select(r => r.BookTitle));
    }

    [Theory]
    [InlineData("loans")]
    [InlineData("refunds")]
    [InlineData("requests")]
    public async Task Unknown_user_is_404(string list)
    {
        var response = await (await AdminAsync()).GetAsync($"/api/users/999/{list}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("loans")]
    [InlineData("refunds")]
    [InlineData("requests")]
    public async Task Customer_cannot_see_other_users_history(string list)
    {
        await _factory.SignedInClientAsync("bob");
        var ana = await _factory.SignedInClientAsync("ana");

        var response = await ana.GetAsync($"/api/users/{await UserIdAsync("bob")}/{list}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
