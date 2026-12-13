namespace BookshopApp.Repository.Entities;

// Links a book to one of its genres; the pair is the key, so a book can't have the same genre twice.
public class BookGenre
{
    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public int GenreId { get; set; }
    public Genre Genre { get; set; } = null!;
}
