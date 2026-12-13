namespace BookshopApp.Services.Models;

// GET /api/admin/stats
// TopSellers: most copies sold. MostPopular: most copies sold plus loans started. Both for the period, top 5.
public record DashboardModel(
    CurrentStats Current,
    PeriodStats Period,
    IReadOnlyList<TopBook> TopSellers,
    IReadOnlyList<TopBook> MostPopular);

// The shop as it is right now.
public record CurrentStats(
    int PendingBorrowRequests,
    int PendingBuyRequests,
    int PendingRefunds,
    int ActiveLoans,
    int OverdueLoans,
    IReadOnlyList<LowStockBook> LowStockBooks);

public record LowStockBook(int Id, string Title, int Stock);

// From and To are whole UTC days, both included. Sales = purchases; CopiesSold counts copies.
// NetIncome = Income - RefundedAmount and can be negative.
public record PeriodStats(
    DateOnly From,
    DateOnly To,
    int Sales,
    int CopiesSold,
    decimal Income,
    int Refunds,
    decimal RefundedAmount,
    decimal NetIncome,
    int LoansStarted);

// Sales counts copies sold.
public record TopBook(int BookId, string Title, int Sales, int Loans);
