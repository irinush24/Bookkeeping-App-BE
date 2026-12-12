namespace BookshopApp.Services.Models;

// IsOverdue: not returned yet and past DueAt.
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
    bool IsOverdue);
