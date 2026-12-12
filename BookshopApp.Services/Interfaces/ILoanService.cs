using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface ILoanService
{
    // Newest first, returned loans included.
    Task<IReadOnlyList<LoanModel>> GetForUserAsync(int userId);
    // Only the user's own active loan; puts the copy back in stock. Other users' loans answer NotFound.
    Task<LoanModel> ReturnAsync(int userId, int loanId);
    // Admin view of loans not returned yet, earliest due first.
    Task<IReadOnlyList<LoanModel>> GetActiveAsync(bool overdueOnly);
}
