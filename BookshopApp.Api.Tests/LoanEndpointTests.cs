using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class LoanEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    // Customer asks to borrow, an admin approves; returns the new loan's id.
    private async Task<int> BorrowAsync(HttpClient customer, int bookId)
    {
        var admin = await _factory.SignedInClientAsync("admin", admin: true);
        var created = await customer.PostAsJsonAsync("/api/requests", new { bookId, type = "Borrow" });
        var request = await created.Content.ReadFromJsonAsync<RequestModel>();
        var approved = await admin.PostAsync($"/api/requests/{request!.Id}/approve", null);
        return (await approved.Content.ReadFromJsonAsync<RequestModel>())!.LoanId!.Value;
    }

    private async Task<int> StockAsync(int bookId)
    {
        var stock = 0;
        await _factory.WithDbAsync(async db => stock = (await db.Books.SingleAsync(b => b.Id == bookId)).Stock);
        return stock;
    }

    [Fact]
    public async Task Mine_lists_own_loans()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var emma = await _factory.AddBookAsync("Emma");
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        await BorrowAsync(ana, dune);
        await BorrowAsync(bob, emma);

        var mine = await ana.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine");

        var loan = Assert.Single(mine!);
        Assert.Equal("Dune", loan.BookTitle);
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime.AddDays(14), loan.DueAt);
        Assert.False(loan.IsOverdue);
    }

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("admin", admin: true);

    [Fact]
    public async Task Return_marks_pending_and_keeps_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        _factory.Time.Advance(TimeSpan.FromDays(3));

        var response = await customer.PostAsync($"/api/loans/{loanId}/return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var loan = await response.Content.ReadFromJsonAsync<LoanModel>();
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, loan!.ReturnRequestedAt);
        Assert.Null(loan.ReturnedAt);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Return_twice_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        await customer.PostAsync($"/api/loans/{loanId}/return", null);

        var response = await customer.PostAsync($"/api/loans/{loanId}/return", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Accept_return_closes_loan_and_restores_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        await customer.PostAsync($"/api/loans/{loanId}/return", null);
        _factory.Time.Advance(TimeSpan.FromDays(1));

        var response = await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/accept-return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var loan = await response.Content.ReadFromJsonAsync<LoanModel>();
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, loan!.ReturnedAt);
        Assert.Equal(1, await StockAsync(bookId));
    }

    [Fact]
    public async Task Accept_unflagged_loan_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var loanId = await BorrowAsync(await _factory.SignedInClientAsync("g-1"), bookId);

        var response = await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/accept-return", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Accept_twice_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        await customer.PostAsync($"/api/loans/{loanId}/return", null);
        var admin = await AdminAsync();
        await admin.PostAsync($"/api/loans/{loanId}/accept-return", null);

        var response = await admin.PostAsync($"/api/loans/{loanId}/accept-return", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await StockAsync(bookId));
    }

    [Fact]
    public async Task Accept_as_customer_returns_403()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        await customer.PostAsync($"/api/loans/{loanId}/return", null);

        var response = await customer.PostAsync($"/api/loans/{loanId}/accept-return", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Reject_return_clears_pending_and_keeps_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        await customer.PostAsync($"/api/loans/{loanId}/return", null);

        var response = await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var loan = await response.Content.ReadFromJsonAsync<LoanModel>();
        Assert.Null(loan!.ReturnRequestedAt);
        Assert.Null(loan.ReturnedAt);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Reject_unflagged_loan_returns_409()
    {
        var loanId = await BorrowAsync(await _factory.SignedInClientAsync("g-1"), await _factory.AddBookAsync());

        var response = await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reject_as_customer_returns_403()
    {
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, await _factory.AddBookAsync());
        await customer.PostAsync($"/api/loans/{loanId}/return", null);

        var response = await customer.PostAsync($"/api/loans/{loanId}/reject-return", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Rejected_return_can_be_flagged_again()
    {
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, await _factory.AddBookAsync());
        await customer.PostAsync($"/api/loans/{loanId}/return", null);
        await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null);

        var response = await customer.PostAsync($"/api/loans/{loanId}/return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull((await response.Content.ReadFromJsonAsync<LoanModel>())!.ReturnRequestedAt);
    }

    [Fact]
    public async Task Accept_unknown_loan_returns_404()
    {
        var response = await (await AdminAsync()).PostAsync("/api/loans/9999/accept-return", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Return_someone_elses_loan_returns_404()
    {
        var bookId = await _factory.AddBookAsync();
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var loanId = await BorrowAsync(ana, bookId);

        var response = await bob.PostAsync($"/api/loans/{loanId}/return", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await StockAsync(bookId));
    }

    [Fact]
    public async Task Overdue_lists_only_loans_past_due()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var emma = await _factory.AddBookAsync("Emma");
        // Sessions expire after 7 days on the same fake clock, so sign in again after each jump
        await BorrowAsync(await _factory.SignedInClientAsync("ana"), dune);
        _factory.Time.Advance(TimeSpan.FromDays(10));
        await BorrowAsync(await _factory.SignedInClientAsync("bob"), emma);
        _factory.Time.Advance(TimeSpan.FromDays(5));
        var admin = await _factory.SignedInClientAsync("admin", admin: true);

        var overdue = await admin.GetFromJsonAsync<List<LoanModel>>("/api/loans?overdue=true");
        var active = await admin.GetFromJsonAsync<List<LoanModel>>("/api/loans");

        var late = Assert.Single(overdue!);
        Assert.Equal("Dune", late.BookTitle);
        Assert.True(late.IsOverdue);
        Assert.Equal(2, active!.Count);
    }

    [Fact]
    public async Task Customer_cannot_list_all_loans()
    {
        var customer = await _factory.SignedInClientAsync("g-1");

        var response = await customer.GetAsync("/api/loans");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Active_loan_blocks_new_request_for_same_book()
    {
        var bookId = await _factory.AddBookAsync(stock: 2);
        var customer = await _factory.SignedInClientAsync("g-1");
        await BorrowAsync(customer, bookId);

        var response = await customer.PostAsJsonAsync("/api/requests", new { bookId, type = "Buy" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // The fake clock also expires the 7-day sign-in cookie, so sign in again after moving it far
    private async Task<HttpClient> LaterAsync(int days, string googleId = "g-1")
    {
        _factory.Time.Advance(TimeSpan.FromDays(days));
        return await _factory.SignedInClientAsync(googleId);
    }

    [Fact]
    public async Task Pending_list_shows_only_flagged_loans_oldest_first()
    {
        var customer = await _factory.SignedInClientAsync("g-1");
        var first = await BorrowAsync(customer, await _factory.AddBookAsync("One"));
        var second = await BorrowAsync(customer, await _factory.AddBookAsync("Two"));
        await BorrowAsync(customer, await _factory.AddBookAsync("Three"));
        await customer.PostAsync($"/api/loans/{second}/return", null);
        _factory.Time.Advance(TimeSpan.FromDays(1));
        await customer.PostAsync($"/api/loans/{first}/return", null);

        var pending = await (await AdminAsync()).GetFromJsonAsync<List<LoanModel>>("/api/loans?returnPending=true");

        Assert.Equal([second, first], pending!.Select(l => l.Id));
    }

    [Fact]
    public async Task Flagged_on_time_is_not_overdue_while_waiting()
    {
        var loanId = await BorrowAsync(await _factory.SignedInClientAsync("g-1"), await _factory.AddBookAsync());
        await (await LaterAsync(9)).PostAsync($"/api/loans/{loanId}/return", null);
        var customer = await LaterAsync(10);

        var mine = await customer.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine");
        var overdue = await (await AdminAsync()).GetFromJsonAsync<List<LoanModel>>("/api/loans?overdue=true");

        Assert.False(Assert.Single(mine!).IsOverdue);
        Assert.Empty(overdue!);
    }

    [Fact]
    public async Task Rejected_after_due_date_is_overdue_again()
    {
        var loanId = await BorrowAsync(await _factory.SignedInClientAsync("g-1"), await _factory.AddBookAsync());
        await (await LaterAsync(9)).PostAsync($"/api/loans/{loanId}/return", null);
        var customer = await LaterAsync(10);

        var rejected = await (await AdminAsync()).PostAsync($"/api/loans/{loanId}/reject-return", null);

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.True((await rejected.Content.ReadFromJsonAsync<LoanModel>())!.IsOverdue);
        Assert.True(Assert.Single((await customer.GetFromJsonAsync<List<LoanModel>>("/api/loans/mine"))!).IsOverdue);
    }
}
