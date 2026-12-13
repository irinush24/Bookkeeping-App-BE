namespace BookshopApp.Repository.Entities;

public class Request
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public RequestType Type { get; set; }

    // Copies asked for; always 1 for Borrow, 1-10 for Buy.
    public int Quantity { get; set; } = 1;
    public RequestStatus Status { get; set; }
    public DateTime RequestedAt { get; set; }

    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public User? DecidedBy { get; set; }

    // Book price per copy at the moment a Buy request is approved; the total is this times Quantity.
    public decimal? PurchasePrice { get; set; }

    public Loan? Loan { get; set; }

    // Refund attempts for a purchase (at most one Pending or Approved).
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();

    // Maps to Postgres' xmin system column; stops two people deciding the same request at once.
    public uint Version { get; set; }
}
