namespace BookshopApp.Services.Models;

// IsOverdue: not returned yet and past DueAt. CanExtend: not returned, not overdue, not extended before.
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
    bool IsOverdue,
    DateTime? ExtendedAt,
    bool CanExtend);
