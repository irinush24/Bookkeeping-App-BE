namespace BookshopApp.Services.Models;

public record RequestModel(
    int Id,
    int BookId,
    string BookTitle,
    int UserId,
    string UserName,
    string Type,
    string Status,
    DateTime RequestedAt,
    DateTime? DecidedAt,
    decimal? PurchasePrice,
    int? LoanId,
    int Quantity,
    // Purchases only: price per copy (PurchasePrice) times Quantity.
    decimal? TotalPrice,
    // Purchases only: when an approved refund gave the money back.
    DateTime? RefundedAt);
