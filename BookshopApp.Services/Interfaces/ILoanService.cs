using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface ILoanService
{
    // Newest first; all loans unless status is given.
    Task<IReadOnlyList<LoanModel>> GetForUserAsync(int userId, LoanStatusFilter? status = null);
    // Only the user's own active loan; puts the copy back in stock. Other users' loans answer NotFound.
    Task<LoanModel> ReturnAsync(int userId, int loanId);
    Task<LoanModel> AcceptReturnAsync(int loanId);
    Task<LoanModel> RejectReturnAsync(int loanId);
    // Own active loan only (others NotFound): DueAt += 14 days, once, and not when overdue.
    Task<LoanModel> ExtendAsync(int userId, int loanId);
    // Admin view of loans not returned yet, earliest due first.
    Task<IReadOnlyList<LoanModel>> GetActiveAsync(bool overdueOnly, bool returnPendingOnly = false);
}
