namespace BookshopApp.Repository.Entities;

// A customer giving back a book they bought. Approved by an admin once the book is back.
public class Refund
{
    // Days after the purchase was approved during which a refund can be asked for (inclusive).
    public const int WindowDays = 14;
    public const int ReasonMaxLength = 500;

    public int Id { get; set; }

    // The approved Buy request being refunded.
    public int PurchaseId { get; set; }
    public Request Purchase { get; set; } = null!;

    public RequestStatus Status { get; set; }
    public string? Reason { get; set; }
    public DateTime RequestedAt { get; set; }

    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public User? DecidedBy { get; set; }

    // Money given back; set on approval to the price paid.
    public decimal? Amount { get; set; }

    // Maps to Postgres' xmin system column; stops two admins deciding the same refund at once.
    public uint Version { get; set; }
}
