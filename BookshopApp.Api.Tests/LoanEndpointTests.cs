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

    [Fact]
    public async Task Return_sets_returned_at_and_restores_stock()
    {
        var bookId = await _factory.AddBookAsync(stock: 1);
        var customer = await _factory.SignedInClientAsync("g-1");
        var loanId = await BorrowAsync(customer, bookId);
        _factory.Time.Advance(TimeSpan.FromDays(3));

        var response = await customer.PostAsync($"/api/loans/{loanId}/return", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var loan = await response.Content.ReadFromJsonAsync<LoanModel>();
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, loan!.ReturnedAt);
        Assert.Equal(1, await StockAsync(bookId));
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
        Assert.Equal(1, await StockAsync(bookId));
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
}
