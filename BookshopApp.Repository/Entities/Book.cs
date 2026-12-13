namespace BookshopApp.Repository.Entities;

public class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string Author { get; set; } = null!;
    public string? Isbn { get; set; }
    public string? Description { get; set; }
    public string? CoverUrl { get; set; }
    public decimal Price { get; set; }
    public int Stock { get; set; }

    // Retired from the catalog: hidden from customers and can't be requested; history stays intact.
    public bool IsArchived { get; set; }

    // Maps to Postgres' xmin system column; guards Stock against concurrent updates.
    public uint Version { get; set; }

    public DateTime CreatedAt { get; set; }

    public ICollection<Request> Requests { get; set; } = new List<Request>();

    public ICollection<BookGenre> BookGenres { get; set; } = new List<BookGenre>();
}
