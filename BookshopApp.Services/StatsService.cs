using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class StatsService(BookshopDbContext db, TimeProvider time) : IStatsService
{
    public const int DefaultPeriodDays = 30;
    public const int LowStockThreshold = 2;
    public const int MaxLowStockBooks = 20;
    public const int TopBooksCount = 5;

    public async Task<DashboardModel> GetDashboardAsync(DateOnly? from, DateOnly? to)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var lastDay = to ?? DateOnly.FromDateTime(now);
        var firstDay = from ?? lastDay.AddDays(-(DefaultPeriodDays - 1));

        if (firstDay > lastDay)
            throw new BadRequestException("'from' must not be after 'to'");

        // Whole days, both included: [first day 00:00, day after last day 00:00)
        var start = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var books = await BookActivityAsync(start, end);

        return new DashboardModel(
            await CurrentAsync(now),
            await PeriodAsync(firstDay, lastDay, start, end),
            Top(books.Where(b => b.Sales > 0), b => b.Sales),
            Top(books, b => b.Sales + b.Loans));
    }

    private async Task<CurrentStats> CurrentAsync(DateTime now)
    {
        var pending = db.Requests.Where(r => r.Status == RequestStatus.Pending);
        var activeLoans = db.Loans.Where(l => l.ReturnedAt == null);

        var lowStock = await db.Books
            .Where(b => !b.IsArchived && b.Stock <= LowStockThreshold)
            .OrderBy(b => b.Stock).ThenBy(b => b.Title).ThenBy(b => b.Id)
            .Take(MaxLowStockBooks)
            .Select(b => new LowStockBook(b.Id, b.Title, b.Stock))
            .ToListAsync();

        return new CurrentStats(
            await pending.CountAsync(r => r.Type == RequestType.Borrow),
            await pending.CountAsync(r => r.Type == RequestType.Buy),
            await db.Refunds.CountAsync(r => r.Status == RequestStatus.Pending),
            await activeLoans.CountAsync(),
            await activeLoans.CountAsync(l => (l.ReturnRequestedAt ?? now) > l.DueAt),
            lowStock);
    }

    private async Task<PeriodStats> PeriodAsync(DateOnly firstDay, DateOnly lastDay, DateTime start, DateTime end)
    {
        var sales = SalesBetween(start, end);
        var refunds = db.Refunds.Where(r =>
            r.Status == RequestStatus.Approved && r.DecidedAt >= start && r.DecidedAt < end);

        var income = await sales.SumAsync(r => (r.PurchasePrice ?? 0m) * r.Quantity);
        var refunded = await refunds.SumAsync(r => r.Amount ?? 0m);

        return new PeriodStats(
            firstDay,
            lastDay,
            await sales.CountAsync(),
            await sales.SumAsync(r => r.Quantity),
            income,
            await refunds.CountAsync(),
            refunded,
            income - refunded,
            await LoansBetween(start, end).CountAsync());
    }

    // Every book sold or borrowed in the period, with its copies sold and loans started
    private async Task<IReadOnlyList<TopBook>> BookActivityAsync(DateTime start, DateTime end)
    {
        var sales = await SalesBetween(start, end)
            .GroupBy(r => r.BookId)
            .Select(g => new { BookId = g.Key, Count = g.Sum(r => r.Quantity) })
            .ToDictionaryAsync(x => x.BookId, x => x.Count);
        var loans = await LoansBetween(start, end)
            .GroupBy(l => l.Request.BookId)
            .Select(g => new { BookId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BookId, x => x.Count);

        var bookIds = sales.Keys.Union(loans.Keys).ToList();
        var titles = await db.Books
            .Where(b => bookIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => b.Title);

        return bookIds
            .Select(id => new TopBook(id, titles[id], sales.GetValueOrDefault(id), loans.GetValueOrDefault(id)))
            .ToList();
    }

    // Ties broken by title, then id, so the order is stable
    private static IReadOnlyList<TopBook> Top(IEnumerable<TopBook> books, Func<TopBook, int> score) =>
        books
            .OrderByDescending(score).ThenBy(b => b.Title).ThenBy(b => b.BookId)
            .Take(TopBooksCount)
            .ToList();

    private IQueryable<Request> SalesBetween(DateTime start, DateTime end) =>
        db.Requests.Where(r => r.Type == RequestType.Buy && r.Status == RequestStatus.Approved &&
                               r.DecidedAt >= start && r.DecidedAt < end);

    private IQueryable<Loan> LoansBetween(DateTime start, DateTime end) =>
        db.Loans.Where(l => l.BorrowedAt >= start && l.BorrowedAt < end);
}
