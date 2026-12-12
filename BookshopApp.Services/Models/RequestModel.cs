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
    int? LoanId);
