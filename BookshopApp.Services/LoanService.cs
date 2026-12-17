using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class LoanService(BookshopDbContext db, TimeProvider time, IBookService bookService, INotifications notifications)
    : ILoanService
{
    public async Task<IReadOnlyList<LoanModel>> GetForUserAsync(int userId, LoanStatusFilter? status = null)
    {
        var query = WithDetails().Where(l => l.Request.UserId == userId);

        query = status switch
        {
            LoanStatusFilter.Active => query.Where(l => l.ReturnedAt == null),
            LoanStatusFilter.Returned => query.Where(l => l.ReturnedAt != null),
            _ => query
        };

        var loans = await query
            .OrderByDescending(l => l.BorrowedAt).ThenByDescending(l => l.Id)
            .ToListAsync();

        return loans.Select(ToModel).ToList();
    }

    // The customer says the book is back; nothing closes until an admin accepts it
    public async Task<LoanModel> ReturnAsync(int userId, int loanId)
    {
        var loan = await FindOwnAsync(userId, loanId);

        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");
        if (loan.ReturnRequestedAt is not null)
            throw new ConflictException("This return is already waiting for confirmation");

        loan.ReturnRequestedAt = time.GetUtcNow().UtcDateTime;
        await SaveOrConflictAsync();

        return ToModel(loan);
    }

    public async Task<LoanModel> AcceptReturnAsync(int loanId)
    {
        var loan = await FindAsync(loanId);
        EnsureReturnPending(loan);

        // Saves the return and the stock change together. The recheck runs before every save attempt:
        // it reloads the loan, so a retry after a concurrent change (a reject, a double accept)
        // works on fresh values and never adds the copy twice
        await bookService.ChangeStockAsync(loan.Request.BookId, +1, recheck: async () =>
        {
            await db.Entry(loan).ReloadAsync();
            EnsureReturnPending(loan);
            loan.ReturnedAt = time.GetUtcNow().UtcDateTime;
        });

        notifications.ReturnAccepted(loan);
        return ToModel(loan);
    }

    // The book didn't arrive: the loan goes back to normal and the customer may flag it again
    public async Task<LoanModel> RejectReturnAsync(int loanId)
    {
        var loan = await FindAsync(loanId);
        EnsureReturnPending(loan);

        loan.ReturnRequestedAt = null;
        await SaveOrConflictAsync();

        notifications.ReturnRejected(loan, IsOverdue(loan, time.GetUtcNow().UtcDateTime));
        return ToModel(loan);
    }

    public async Task<LoanModel> ExtendAsync(int userId, int loanId)
    {
        var loan = await FindOwnAsync(userId, loanId);
        var now = time.GetUtcNow().UtcDateTime;

        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");
        if (loan.ReturnRequestedAt is not null)
            throw new ConflictException("This return is waiting for confirmation; it can't be extended");
        if (loan.ExtendedAt is not null)
            throw new ConflictException("This loan has already been extended once");
        if (IsOverdue(loan, now))
            throw new ConflictException("Overdue loans can't be extended; please return the book");

        loan.DueAt = loan.DueAt.AddDays(Loan.ExtensionDays);
        loan.ExtendedAt = now;
        // The new due date gets its own reminder
        loan.DueReminderSentAt = null;

        await SaveOrConflictAsync();

        return ToModel(loan);
    }

    public async Task<IReadOnlyList<LoanModel>> GetActiveAsync(bool overdueOnly, bool returnPendingOnly = false)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var query = WithDetails().Where(l => l.ReturnedAt == null);

        if (overdueOnly)
            query = query.Where(l => (l.ReturnRequestedAt ?? now) > l.DueAt);
        if (returnPendingOnly)
            query = query.Where(l => l.ReturnRequestedAt != null);

        var loans = await (returnPendingOnly
                ? query.OrderBy(l => l.ReturnRequestedAt).ThenBy(l => l.Id)
                : query.OrderBy(l => l.DueAt).ThenBy(l => l.Id))
            .ToListAsync();
        return loans.Select(ToModel).ToList();
    }

    private static void EnsureReturnPending(Loan loan)
    {
        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");
        if (loan.ReturnRequestedAt is null)
            throw new ConflictException("The customer hasn't returned this book yet");
    }

    private async Task SaveOrConflictAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This loan was changed at the same time; try again");
        }
    }

    private async Task<Loan> FindAsync(int loanId) =>
        await WithDetails().SingleOrDefaultAsync(l => l.Id == loanId)
            ?? throw new NotFoundException("Loan not found");

    // Other users' loans answer NotFound so their existence isn't revealed
    private async Task<Loan> FindOwnAsync(int userId, int loanId) =>
        await WithDetails().SingleOrDefaultAsync(l => l.Id == loanId && l.Request.UserId == userId)
            ?? throw new NotFoundException("Loan not found");

    // Lateness counts up to the customer's return flag, so a slow admin never makes them overdue
    private static bool IsOverdue(Loan loan, DateTime now) =>
        loan.ReturnedAt is null && (loan.ReturnRequestedAt ?? now) > loan.DueAt;

    private IQueryable<Loan> WithDetails() =>
        db.Loans.Include(l => l.Request).ThenInclude(r => r.Book)
            .Include(l => l.Request).ThenInclude(r => r.User);

    private LoanModel ToModel(Loan l)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var overdue = IsOverdue(l, now);

        return new(l.Id, l.RequestId, l.Request.BookId, l.Request.Book.Title, l.Request.UserId, l.Request.User.Name,
            l.BorrowedAt, l.DueAt, l.ReturnedAt, l.ReturnRequestedAt,
            IsOverdue: overdue,
            ExtendedAt: l.ExtendedAt,
            CanExtend: l.ReturnedAt is null && l.ReturnRequestedAt is null && l.ExtendedAt is null && !overdue);
    }
}
