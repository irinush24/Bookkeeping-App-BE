namespace BookshopApp.Repository.Entities;

public class Loan
{
    public const int DefaultLoanDays = 14;

    public int Id { get; set; }

    public int RequestId { get; set; }
    public Request Request { get; set; } = null!;

    public DateTime BorrowedAt { get; set; }
    public DateTime DueAt { get; set; }

    // Null while the book is still out.
    public DateTime? ReturnedAt { get; set; }
}
