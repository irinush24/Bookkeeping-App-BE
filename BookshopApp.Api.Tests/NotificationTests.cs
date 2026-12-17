using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class NotificationTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("admin", admin: true);

    private static async Task<RequestModel> AskAsync(HttpClient customer, int bookId, string type, int quantity = 1)
    {
        var response = await customer.PostAsJsonAsync("/api/requests", new { bookId, type, quantity });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RequestModel>())!;
    }

    [Fact]
    public async Task Approving_a_borrow_emails_the_customer_with_the_due_date()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("Dune"), "Borrow");

        (await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("approved", email.Subject);
        Assert.Contains("Dune", email.HtmlBody);
        Assert.Contains("15 December 2026", email.HtmlBody);
    }

    [Fact]
    public async Task Approving_a_buy_emails_the_customer_with_the_total()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("Dune", stock: 3, price: 10m), "Buy", quantity: 2);

        (await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("purchase of Dune was approved", email.Subject);
        Assert.Contains("20.00", email.HtmlBody);
    }

    [Fact]
    public async Task Rejecting_a_request_emails_the_customer()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("Dune"), "Borrow");

        (await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/reject", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("borrow request for Dune was rejected", email.Subject);
    }

    [Fact]
    public async Task Archiving_a_book_emails_every_customer_with_a_pending_request()
    {
        var bookId = await _factory.AddBookAsync("Dune", stock: 5);
        await AskAsync(await _factory.SignedInClientAsync("ana"), bookId, "Borrow");
        await AskAsync(await _factory.SignedInClientAsync("bob"), bookId, "Buy");

        (await (await AdminAsync()).PostAsync($"/api/books/{bookId}/archive", null)).EnsureSuccessStatusCode();

        Assert.Contains("no longer available", Assert.Single(_factory.Emails.To("ana@example.com")).HtmlBody);
        Assert.Contains("no longer available", Assert.Single(_factory.Emails.To("bob@example.com")).HtmlBody);
    }

    [Fact]
    public async Task Cancelling_a_request_sends_nothing()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("Dune"), "Borrow");

        (await ana.PostAsync($"/api/requests/{request.Id}/cancel", null)).EnsureSuccessStatusCode();

        Assert.Empty(_factory.Emails.Sent);
    }

    [Fact]
    public async Task A_failed_approval_sends_nothing()
    {
        var bookId = await _factory.AddBookAsync("Dune", stock: 1);
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var first = await AskAsync(ana, bookId, "Buy");
        var second = await AskAsync(bob, bookId, "Buy");
        var admin = await AdminAsync();
        await admin.PostAsync($"/api/requests/{first.Id}/approve", null);

        var response = await admin.PostAsync($"/api/requests/{second.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(_factory.Emails.To("bob@example.com"));
    }

    [Fact]
    public async Task Refund_decisions_email_the_customer()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var admin = await AdminAsync();
        var approvedPurchase = await AskAsync(ana, await _factory.AddBookAsync("Dune", stock: 2, price: 10m), "Buy", quantity: 2);
        var rejectedPurchase = await AskAsync(ana, await _factory.AddBookAsync("Emma"), "Buy");
        await admin.PostAsync($"/api/requests/{approvedPurchase.Id}/approve", null);
        await admin.PostAsync($"/api/requests/{rejectedPurchase.Id}/approve", null);

        var approve = await (await ana.PostAsJsonAsync("/api/refunds", new { purchaseId = approvedPurchase.Id })).Content.ReadFromJsonAsync<RefundModel>();
        var reject = await (await ana.PostAsJsonAsync("/api/refunds", new { purchaseId = rejectedPurchase.Id })).Content.ReadFromJsonAsync<RefundModel>();
        (await admin.PostAsync($"/api/refunds/{approve!.Id}/approve", null)).EnsureSuccessStatusCode();
        (await admin.PostAsync($"/api/refunds/{reject!.Id}/reject", null)).EnsureSuccessStatusCode();

        var emails = _factory.Emails.To("ana@example.com");
        var approved = Assert.Single(emails, e => e.Subject == "Your refund for Dune was approved");
        Assert.Contains("20.00", approved.HtmlBody);
        Assert.Single(emails, e => e.Subject == "Your refund for Emma was rejected");
    }

    [Fact]
    public async Task Book_titles_are_html_encoded()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("<b>Dune</b>"), "Borrow");

        await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/reject", null);

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("&lt;b&gt;Dune&lt;/b&gt;", email.HtmlBody);
        Assert.DoesNotContain("<b>Dune</b>", email.HtmlBody);
    }

    [Fact]
    public async Task Config_admin_gets_one_email_the_first_time_they_are_promoted()
    {
        using var factory = _factory.WithWebHostBuilder(b => b.UseSetting("Admin:Emails:0", "boss@example.com"));

        await SignInAsync(factory, "boss");
        await SignInAsync(factory, "boss");

        var email = Assert.Single(_factory.Emails.To("boss@example.com"));
        Assert.Equal("You're now a Bookshop admin", email.Subject);
    }

    [Fact]
    public async Task Role_changes_through_the_endpoint_send_nothing()
    {
        await _factory.SignedInClientAsync("ana");
        var admin = await AdminAsync();
        var anaId = 0;
        await _factory.WithDbAsync(async db => anaId = (await db.Users.SingleAsync(u => u.GoogleId == "ana")).Id);

        (await admin.PutAsJsonAsync($"/api/users/{anaId}/role", new { role = "Admin" })).EnsureSuccessStatusCode();

        Assert.Empty(_factory.Emails.Sent);
    }

    private static async Task SignInAsync(WebApplicationFactory<Program> factory, string googleId)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        var response = await client.PostAsJsonAsync("/api/auth/verify", new { token = $"valid:{googleId}:{googleId}@example.com:{googleId}" });
        response.EnsureSuccessStatusCode();
    }

    // Borrows Dune for ana, flags the return and clears the approval email.
    private async Task<(HttpClient Ana, int LoanId)> FlaggedReturnAsync()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var request = await AskAsync(ana, await _factory.AddBookAsync("Dune"), "Borrow");
        var approved = await (await (await AdminAsync()).PostAsync($"/api/requests/{request.Id}/approve", null))
            .Content.ReadFromJsonAsync<RequestModel>();
        _factory.Emails.Clear();
        (await ana.PostAsync($"/api/loans/{approved!.LoanId}/return", null)).EnsureSuccessStatusCode();
        return (ana, approved.LoanId!.Value);
    }

    [Fact]
    public async Task Flagging_a_return_sends_nothing()
    {
        await FlaggedReturnAsync();

        Assert.Empty(_factory.Emails.To("ana@example.com"));
    }

    [Fact]
    public async Task Accepting_a_return_emails_the_customer()
    {
        var (_, loanId) = await FlaggedReturnAsync();

        (await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/accept-return", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("return", email.Subject);
        Assert.Contains("Dune", email.Subject);
        Assert.Contains("Dune", email.HtmlBody);
    }

    [Fact]
    public async Task Rejecting_a_return_emails_the_customer_with_the_due_date()
    {
        var (_, loanId) = await FlaggedReturnAsync();

        (await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("Dune", email.Subject);
        Assert.Contains("received", email.HtmlBody);
        Assert.Contains("15 December 2026", email.HtmlBody);
    }

    [Fact]
    public async Task Rejecting_a_return_after_the_due_date_says_it_is_overdue()
    {
        var (_, loanId) = await FlaggedReturnAsync();
        _factory.Time.Advance(TimeSpan.FromDays(15));

        (await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null)).EnsureSuccessStatusCode();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Contains("was due back on <strong>15 December 2026</strong>", email.HtmlBody);
        Assert.Contains("overdue", email.HtmlBody);
    }
}
