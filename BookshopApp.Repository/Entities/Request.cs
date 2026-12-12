namespace BookshopApp.Repository.Entities;

public class Request
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public RequestType Type { get; set; }
    public RequestStatus Status { get; set; }
    public DateTime RequestedAt { get; set; }

    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public User? DecidedBy { get; set; }

    // Book price at the moment a Buy request is approved.
    public decimal? PurchasePrice { get; set; }

    public Loan? Loan { get; set; }

    // Maps to Postgres' xmin system column; stops two people deciding the same request at once.
    public uint Version { get; set; }
}
