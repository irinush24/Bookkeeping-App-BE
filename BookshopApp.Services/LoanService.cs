using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class LoanService(BookshopDbContext db, TimeProvider time, IBookService bookService) : ILoanService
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

    public async Task<LoanModel> ReturnAsync(int userId, int loanId)
    {
        var loan = await FindOwnAsync(userId, loanId);

        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");

        // Saves the return and the stock change together. The recheck runs before every save attempt:
        // it reloads the loan, so a retry after a concurrent change (an extension, a double return)
        // works on fresh values and never adds the copy twice
        await bookService.ChangeStockAsync(loan.Request.BookId, +1, recheck: async () =>
        {
            await db.Entry(loan).ReloadAsync();
            if (loan.ReturnedAt is not null)
                throw new ConflictException("This book has already been returned");
            loan.ReturnedAt = time.GetUtcNow().UtcDateTime;
        });

        return ToModel(loan);
    }

    public async Task<LoanModel> ExtendAsync(int userId, int loanId)
    {
        var loan = await FindOwnAsync(userId, loanId);
        var now = time.GetUtcNow().UtcDateTime;

        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");
        if (loan.ExtendedAt is not null)
            throw new ConflictException("This loan has already been extended once");
        if (IsOverdue(loan, now))
            throw new ConflictException("Overdue loans can't be extended; please return the book");

        loan.DueAt = loan.DueAt.AddDays(Loan.ExtensionDays);
        loan.ExtendedAt = now;
        // The new due date gets its own reminder
        loan.DueReminderSentAt = null;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This loan was changed at the same time; try again");
        }

        return ToModel(loan);
    }

    public async Task<IReadOnlyList<LoanModel>> GetActiveAsync(bool overdueOnly)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var query = WithDetails().Where(l => l.ReturnedAt == null);

        if (overdueOnly)
            query = query.Where(l => l.DueAt < now);

        var loans = await query.OrderBy(l => l.DueAt).ThenBy(l => l.Id).ToListAsync();
        return loans.Select(ToModel).ToList();
    }

    // Other users' loans answer NotFound so their existence isn't revealed
    private async Task<Loan> FindOwnAsync(int userId, int loanId) =>
        await WithDetails().SingleOrDefaultAsync(l => l.Id == loanId && l.Request.UserId == userId)
            ?? throw new NotFoundException("Loan not found");

    private static bool IsOverdue(Loan loan, DateTime now) => loan.ReturnedAt is null && now > loan.DueAt;

    private IQueryable<Loan> WithDetails() =>
        db.Loans.Include(l => l.Request).ThenInclude(r => r.Book)
            .Include(l => l.Request).ThenInclude(r => r.User);

    private LoanModel ToModel(Loan l)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var overdue = IsOverdue(l, now);

        return new(l.Id, l.RequestId, l.Request.BookId, l.Request.Book.Title, l.Request.UserId, l.Request.User.Name,
            l.BorrowedAt, l.DueAt, l.ReturnedAt,
            IsOverdue: overdue,
            ExtendedAt: l.ExtendedAt,
            CanExtend: l.ReturnedAt is null && l.ExtendedAt is null && !overdue);
    }
}
