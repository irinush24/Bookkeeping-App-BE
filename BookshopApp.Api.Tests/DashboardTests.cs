using System.Net;
using System.Net.Http.Json;
using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

// The factory's clock starts at 2026-12-01 09:00 UTC; data is written straight to the database
// with the dates each test needs.
public class DashboardTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Today = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private Task<HttpClient> AdminAsync() => _factory.SignedInClientAsync("admin", admin: true);

    private async Task<DashboardModel> StatsAsync(string query = "")
    {
        var response = await (await AdminAsync()).GetAsync("/api/admin/stats" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DashboardModel>())!;
    }

    private async Task SeedAsync(Action<BookshopDbContext, User> seed)
    {
        await _factory.SignedInClientAsync("ana");
        await _factory.WithDbAsync(async db =>
        {
            seed(db, await db.Users.SingleAsync(u => u.GoogleId == "ana"));
            await db.SaveChangesAsync();
        });
    }

    private static Book NewBook(string title, int stock = 5, bool archived = false) =>
        new() { Title = title, Author = "A", Price = 10m, Stock = stock, IsArchived = archived };

    private static Request Sale(User user, Book book, decimal price, DateTime at) => new()
    {
        User = user, Book = book, Type = RequestType.Buy, Status = RequestStatus.Approved,
        RequestedAt = at, DecidedAt = at, PurchasePrice = price
    };

    private static Request Borrowed(User user, Book book, DateTime at, DateTime? returned = null) => new()
    {
        User = user, Book = book, Type = RequestType.Borrow, Status = RequestStatus.Approved,
        RequestedAt = at, DecidedAt = at,
        Loan = new Loan { BorrowedAt = at, DueAt = at.AddDays(14), ReturnedAt = returned }
    };

    [Fact]
    public async Task Customer_cannot_see_stats()
    {
        var ana = await _factory.SignedInClientAsync("ana");

        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/admin/stats")).StatusCode);
    }

    [Fact]
    public async Task Current_numbers()
    {
        await SeedAsync((db, ana) =>
        {
            var dune = NewBook("Dune");
            db.Requests.AddRange(
                new Request { User = ana, Book = dune, Type = RequestType.Borrow, Status = RequestStatus.Pending },
                new Request { User = ana, Book = NewBook("Emma"), Type = RequestType.Buy, Status = RequestStatus.Pending },
                new Request { User = ana, Book = NewBook("Faust"), Type = RequestType.Buy, Status = RequestStatus.Pending },
                Borrowed(ana, NewBook("Gone"), Today.AddDays(-20)),                       // overdue
                Borrowed(ana, NewBook("Hamlet"), Today.AddDays(-2)),                      // active
                Borrowed(ana, NewBook("Iliad"), Today.AddDays(-30), Today.AddDays(-25))); // returned
            var sold = Sale(ana, NewBook("Jane Eyre"), 10m, Today.AddDays(-1));
            db.Requests.Add(sold);
            db.Refunds.Add(new Refund { Purchase = sold, Status = RequestStatus.Pending, RequestedAt = Today });
            db.Books.AddRange(NewBook("Low One", stock: 1), NewBook("Out", stock: 0),
                NewBook("Two Left", stock: 2), NewBook("Hidden", stock: 0, archived: true));
        });

        var current = (await StatsAsync()).Current;

        Assert.Equal(1, current.PendingBorrowRequests);
        Assert.Equal(2, current.PendingBuyRequests);
        Assert.Equal(1, current.PendingRefunds);
        Assert.Equal(2, current.ActiveLoans);
        Assert.Equal(1, current.OverdueLoans);
        Assert.Equal(["Out", "Low One", "Two Left"], current.LowStockBooks.Select(b => b.Title));
        Assert.Equal([0, 1, 2], current.LowStockBooks.Select(b => b.Stock));
    }

    [Fact]
    public async Task Period_counts_only_what_happened_inside_it()
    {
        var from = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);
        await SeedAsync((db, ana) =>
        {
            var early = Sale(ana, NewBook("Early"), 100m, from.AddSeconds(-1));          // before
            db.Requests.AddRange(
                early,
                Sale(ana, NewBook("First"), 20m, from),                                // first moment
                Sale(ana, NewBook("Last"), 30.5m, to.AddDays(1).AddSeconds(-1)),       // last moment of 'to'
                Sale(ana, NewBook("Late"), 100m, to.AddDays(1)),                       // after
                Borrowed(ana, NewBook("Loan In"), from.AddDays(3)),
                Borrowed(ana, NewBook("Loan Out"), from.AddDays(-3)));
            // Bought before the period, refunded inside it: counts as a refund, not a sale
            db.Refunds.Add(new Refund
            {
                Purchase = early, Status = RequestStatus.Approved, RequestedAt = from.AddDays(1),
                DecidedAt = from.AddDays(1), Amount = 100m
            });
        });

        var period = (await StatsAsync("?from=2026-11-10&to=2026-11-20")).Period;

        Assert.Equal(new DateOnly(2026, 11, 10), period.From);
        Assert.Equal(new DateOnly(2026, 11, 20), period.To);
        Assert.Equal(2, period.Sales);
        Assert.Equal(50.5m, period.Income);
        Assert.Equal(1, period.Refunds);
        Assert.Equal(100m, period.RefundedAmount);
        Assert.Equal(-49.5m, period.NetIncome);
        Assert.Equal(1, period.LoansStarted);
    }

    [Fact]
    public async Task Default_period_is_the_last_30_days_including_today()
    {
        await SeedAsync((db, ana) => db.Requests.AddRange(
            Sale(ana, NewBook("Today"), 1m, Today),
            Sale(ana, NewBook("Day 30"), 2m, new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc)),
            Sale(ana, NewBook("Day 31"), 4m, new DateTime(2026, 11, 1, 23, 59, 59, DateTimeKind.Utc))));

        var period = (await StatsAsync()).Period;

        Assert.Equal(new DateOnly(2026, 11, 2), period.From);
        Assert.Equal(new DateOnly(2026, 12, 1), period.To);
        Assert.Equal(3m, period.Income);
    }

    // Dune: 1 sale + 2 loans, Emma: 2 sales, Faust: 1 sale + 1 loan, Loaned: 4 loans, Single 1-4: 1 sale each
    private Task SeedRankingAsync() => SeedAsync((db, ana) =>
    {
        var dune = NewBook("Dune");
        var emma = NewBook("Emma");
        var faust = NewBook("Faust");
        var loaned = NewBook("Loaned");
        db.Requests.AddRange(
            Sale(ana, dune, 1m, Today), Borrowed(ana, dune, Today), Borrowed(ana, dune, Today.AddDays(-1)),
            Sale(ana, emma, 1m, Today), Sale(ana, emma, 1m, Today),
            Borrowed(ana, faust, Today), Sale(ana, faust, 1m, Today));
        for (var i = 1; i <= 4; i++)
        {
            db.Requests.Add(Borrowed(ana, loaned, Today.AddDays(-i)));
            db.Requests.Add(Sale(ana, NewBook($"Single {i}"), 1m, Today));
        }
    });

    [Fact]
    public async Task Most_popular_ranks_sales_plus_loans()
    {
        await SeedRankingAsync();

        var popular = (await StatsAsync()).MostPopular;

        Assert.Equal(["Loaned", "Dune", "Emma", "Faust", "Single 1"], popular.Select(b => b.Title));
        Assert.Equal((0, 4), (popular[0].Sales, popular[0].Loans));
        Assert.Equal((1, 2), (popular[1].Sales, popular[1].Loans));
    }

    [Fact]
    public async Task Top_sellers_rank_copies_sold_only()
    {
        await SeedRankingAsync();

        var sellers = (await StatsAsync()).TopSellers;

        // Loaned was never bought, so it isn't a seller however often it was borrowed
        Assert.Equal(["Emma", "Dune", "Faust", "Single 1", "Single 2"], sellers.Select(b => b.Title));
        Assert.Equal((2, 0), (sellers[0].Sales, sellers[0].Loans));
        Assert.Equal((1, 2), (sellers[1].Sales, sellers[1].Loans));
    }

    [Fact]
    public async Task Empty_shop_gives_zeros()
    {
        var stats = await StatsAsync();

        Assert.Equal(0, stats.Period.Sales);
        Assert.Equal(0m, stats.Period.NetIncome);
        Assert.Empty(stats.TopSellers);
        Assert.Empty(stats.MostPopular);
        Assert.Empty(stats.Current.LowStockBooks);
    }

    [Theory]
    [InlineData("?from=2026-11-20&to=2026-11-10")]
    [InlineData("?from=yesterday")]
    public async Task Bad_period_is_400(string query)
    {
        var response = await (await AdminAsync()).GetAsync("/api/admin/stats" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Overdue_count_ignores_returns_flagged_on_time()
    {
        await SeedAsync((db, ana) =>
        {
            var flagged = Borrowed(ana, NewBook("Gone"), Today.AddDays(-20));
            flagged.Loan!.ReturnRequestedAt = Today.AddDays(-10);                    // flagged before due
            db.Requests.AddRange(flagged, Borrowed(ana, NewBook("Hamlet"), Today.AddDays(-20)));  // overdue
        });

        var current = (await StatsAsync()).Current;

        Assert.Equal(2, current.ActiveLoans);
        Assert.Equal(1, current.OverdueLoans);
    }
}
