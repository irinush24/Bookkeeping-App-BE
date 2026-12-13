namespace BookshopApp.Services.Models;

// Amount is set once the refund is approved.
public record RefundModel(
    int Id,
    int PurchaseId,
    int BookId,
    string BookTitle,
    int UserId,
    string UserName,
    string Status,
    string? Reason,
    DateTime RequestedAt,
    DateTime? DecidedAt,
    decimal? Amount);
