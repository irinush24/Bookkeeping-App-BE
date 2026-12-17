using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class LoanExtensionTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<LoanModel> BorrowAsync(HttpClient customer, string title = "Dune")
    {
        var bookId = await _factory.AddBookAsync(title);
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var created = await customer.PostAsJsonAsync("/api/requests", new { bookId, type = "Borrow" });
        var request = await created.Content.ReadFromJsonAsync<RequestModel>();
        await admin.PostAsync($"/api/requests/{request!.Id}/approve", null);
        var loans = await customer.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine");
        return loans!.Single(l => l.BookTitle == title);
    }

    // The fake clock also expires the 7-day sign-in cookie, so sign in again after moving it far
    private async Task<HttpClient> LaterAsync(TimeSpan by, string googleId = "ana")
    {
        _factory.Time.Advance(by);
        return await _factory.SignedInClientAsync(googleId);
    }

    private static Task<HttpResponseMessage> ExtendAsync(HttpClient client, int loanId) =>
        client.PostAsync($"/api/loans/{loanId}/extend", null);

    [Fact]
    public async Task Fresh_loan_can_be_extended()
    {
        var ana = await _factory.SignedInClientAsync("ana");

        var loan = await BorrowAsync(ana);

        Assert.True(loan.CanExtend);
        Assert.Null(loan.ExtendedAt);
    }

    [Fact]
    public async Task Extend_moves_due_date_by_14_days()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        ana = await LaterAsync(TimeSpan.FromDays(10));

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var extended = (await response.Content.ReadFromJsonAsync<LoanModel>())!;
        Assert.Equal(loan.DueAt.AddDays(14), extended.DueAt);
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, extended.ExtendedAt);
        Assert.False(extended.CanExtend);
    }

    [Fact]
    public async Task Second_extension_is_409()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        await ExtendAsync(ana, loan.Id);

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Overdue_loan_cannot_be_extended()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        ana = await LaterAsync(TimeSpan.FromDays(14) + TimeSpan.FromSeconds(1));

        var mine = await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine");
        var response = await ExtendAsync(ana, loan.Id);

        Assert.False(Assert.Single(mine!).CanExtend);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Extending_at_the_due_moment_is_still_allowed()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        ana = await LaterAsync(TimeSpan.FromDays(14));

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Returned_loan_cannot_be_extended()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        await _factory.ReturnLoanAsync(ana, loan.Id);

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Someone_elses_loan_is_404()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var loan = await BorrowAsync(ana);

        var response = await ExtendAsync(bob, loan.Id);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Accepting_a_return_racing_with_another_change_still_succeeds_once()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        int bookId = loan.BookId;
        (await ana.PostAsync($"/api/loans/{loan.Id}/return", null)).EnsureSuccessStatusCode();
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        _factory.BeforeNextSave(async db =>
        {
            var other = await db.Loans.SingleAsync(l => l.Id == loan.Id);
            other.DueAt = other.DueAt.AddDays(14);
            other.ExtendedAt = _factory.Time.GetUtcNow().UtcDateTime;
            other.Version++;
            await db.SaveChangesAsync();
        });

        var response = await admin.PostAsync($"/api/loans/{loan.Id}/accept-return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _factory.WithDbAsync(async db =>
        {
            Assert.Equal(1, (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
            Assert.NotNull((await db.Loans.SingleAsync(l => l.Id == loan.Id)).ReturnedAt);
        });
    }

    [Fact]
    public async Task Change_at_the_same_time_is_409_and_due_date_moves_once()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        // Another extension lands between our checks and our save
        _factory.BeforeNextSave(async db =>
        {
            var other = await db.Loans.SingleAsync(l => l.Id == loan.Id);
            other.DueAt = other.DueAt.AddDays(14);
            other.ExtendedAt = _factory.Time.GetUtcNow().UtcDateTime;
            other.Version++;
            await db.SaveChangesAsync();
        });

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await _factory.WithDbAsync(async db =>
            Assert.Equal(loan.DueAt.AddDays(14), (await db.Loans.SingleAsync(l => l.Id == loan.Id)).DueAt));
    }

    [Fact]
    public async Task Pending_return_cannot_be_extended()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var loan = await BorrowAsync(ana);
        (await ana.PostAsync($"/api/loans/{loan.Id}/return", null)).EnsureSuccessStatusCode();

        var response = await ExtendAsync(ana, loan.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(Assert.Single((await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine"))!).CanExtend);
    }
}
