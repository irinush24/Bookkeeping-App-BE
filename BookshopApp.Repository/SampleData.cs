using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository;

// Development-only catalog so the frontend has something to show. Runs when Seed:SampleBooks is true.
public static class SampleData
{
    private static readonly (string Title, string Author, string Isbn, decimal Price, int Stock, string Description)[] Books =
    [
        ("Pride and Prejudice", "Jane Austen", "SAMPLE-0001", 29.99m, 5, "Elizabeth Bennet and Mr Darcy misjudge each other."),
        ("Moby-Dick", "Herman Melville", "SAMPLE-0002", 39.50m, 3, "Captain Ahab hunts the white whale."),
        ("Frankenstein", "Mary Shelley", "SAMPLE-0003", 24.00m, 4, "A scientist creates life and regrets it."),
        ("The Count of Monte Cristo", "Alexandre Dumas", "SAMPLE-0004", 45.00m, 2, "Wrongly imprisoned, Edmond Dantès plans his revenge."),
        ("Crime and Punishment", "Fyodor Dostoevsky", "SAMPLE-0005", 34.90m, 3, "A student commits a murder and wrestles with guilt."),
        ("Jane Eyre", "Charlotte Brontë", "SAMPLE-0006", 27.50m, 4, "An orphan governess finds independence and love."),
        ("The Picture of Dorian Gray", "Oscar Wilde", "SAMPLE-0007", 22.00m, 6, "A portrait ages while its subject stays young."),
        ("Dracula", "Bram Stoker", "SAMPLE-0008", 26.00m, 1, "A count from Transylvania travels to England."),
        ("War and Peace", "Leo Tolstoy", "SAMPLE-0009", 55.00m, 2, "Families caught up in Napoleon's invasion of Russia."),
        ("The Adventures of Sherlock Holmes", "Arthur Conan Doyle", "SAMPLE-0010", 31.00m, 5, "Twelve cases for the detective of Baker Street."),
    ];

    // Adds the sample books only when there are no books yet; returns how many were added.
    public static async Task<int> SeedBooksAsync(BookshopDbContext db, DateTime now)
    {
        if (await db.Books.AnyAsync())
            return 0;

        db.Books.AddRange(Books.Select(b => new Book
        {
            Title = b.Title,
            Author = b.Author,
            Isbn = b.Isbn,
            Description = b.Description,
            Price = b.Price,
            Stock = b.Stock,
            CreatedAt = now
        }));

        await db.SaveChangesAsync();
        return Books.Length;
    }
}
