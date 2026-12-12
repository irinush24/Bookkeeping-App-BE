using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class LoanService(BookshopDbContext db, TimeProvider time, IBookService bookService) : ILoanService
{
    public async Task<IReadOnlyList<LoanModel>> GetForUserAsync(int userId)
    {
        var loans = await WithDetails()
            .Where(l => l.Request.UserId == userId)
            .OrderByDescending(l => l.BorrowedAt).ThenByDescending(l => l.Id)
            .ToListAsync();

        return loans.Select(ToModel).ToList();
    }

    public async Task<LoanModel> ReturnAsync(int userId, int loanId)
    {
        var loan = await WithDetails().SingleOrDefaultAsync(l => l.Id == loanId && l.Request.UserId == userId)
            ?? throw new NotFoundException("Loan not found");

        if (loan.ReturnedAt is not null)
            throw new ConflictException("This book has already been returned");

        loan.ReturnedAt = time.GetUtcNow().UtcDateTime;

        // Saves the return and the stock change together; the recheck stops a double return
        // from adding the copy twice when the save is retried after a concurrency conflict
        await bookService.ChangeStockAsync(loan.Request.BookId, +1, recheck: () => EnsureNotReturnedAsync(loanId));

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

    private async Task EnsureNotReturnedAsync(int loanId)
    {
        var returned = await db.Loans.Where(l => l.Id == loanId).Select(l => l.ReturnedAt != null).SingleAsync();

        if (returned)
            throw new ConflictException("This book has already been returned");
    }

    private IQueryable<Loan> WithDetails() =>
        db.Loans.Include(l => l.Request).ThenInclude(r => r.Book)
            .Include(l => l.Request).ThenInclude(r => r.User);

    private LoanModel ToModel(Loan l) =>
        new(l.Id, l.RequestId, l.Request.BookId, l.Request.Book.Title, l.Request.UserId, l.Request.User.Name,
            l.BorrowedAt, l.DueAt, l.ReturnedAt,
            IsOverdue: l.ReturnedAt is null && time.GetUtcNow().UtcDateTime > l.DueAt);
}
