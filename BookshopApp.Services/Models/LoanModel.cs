namespace BookshopApp.Services.Models;

// ReturnRequestedAt: the customer says it's back; an admin still has to confirm (ReturnedAt).
// IsOverdue: not returned and past DueAt, counting only up to ReturnRequestedAt when the customer flagged it.
// CanExtend: not returned, no return pending, not overdue, not extended before.
public record LoanModel(
    int Id,
    int RequestId,
    int BookId,
    string BookTitle,
    int UserId,
    string UserName,
    DateTime BorrowedAt,
    DateTime DueAt,
    DateTime? ReturnedAt,
    DateTime? ReturnRequestedAt,
    bool IsOverdue,
    DateTime? ExtendedAt,
    bool CanExtend);
