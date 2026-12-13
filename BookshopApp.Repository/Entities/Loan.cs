namespace BookshopApp.Repository.Entities;

public class Loan
{
    public const int DefaultLoanDays = 14;
    public const int ExtensionDays = 14;
    // Active loans plus pending Borrow requests one user may have at once.
    public const int MaxActiveLoans = 3;

    public int Id { get; set; }

    public int RequestId { get; set; }
    public Request Request { get; set; } = null!;

    public DateTime BorrowedAt { get; set; }
    public DateTime DueAt { get; set; }

    // Null while the book is still out.
    public DateTime? ReturnedAt { get; set; }

    // Set when the customer used their one extension.
    public DateTime? ExtendedAt { get; set; }

    // Maps to Postgres' xmin system column; stops an extension and a return (or two extensions) colliding.
    public uint Version { get; set; }
}
