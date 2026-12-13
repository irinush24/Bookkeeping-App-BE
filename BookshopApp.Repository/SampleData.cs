using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository;

// Development-only catalog so the frontend has something to show. Runs when Seed:SampleBooks is true.
public static class SampleData
{
    private static readonly (string Name, string Description)[] Genres =
    [
        ("Classics", "Books that have stood the test of time."),
        ("Romance", "Love stories, happy endings optional."),
        ("Adventure", "Journeys, danger and daring."),
        ("Gothic & Horror", "Dark castles, monsters and dread."),
        ("Psychological", "Stories driven by the inner life of their characters."),
        ("Mystery", "Crimes, clues and detectives."),
    ];

    private static readonly (string Title, string Author, string Isbn, decimal Price, int Stock, string Description, string[] Genres)[] Books =
    [
        ("Pride and Prejudice", "Jane Austen", "SAMPLE-0001", 29.99m, 5, "Elizabeth Bennet and Mr Darcy misjudge each other.", ["Classics", "Romance"]),
        ("Moby-Dick", "Herman Melville", "SAMPLE-0002", 39.50m, 3, "Captain Ahab hunts the white whale.", ["Classics", "Adventure"]),
        ("Frankenstein", "Mary Shelley", "SAMPLE-0003", 24.00m, 4, "A scientist creates life and regrets it.", ["Classics", "Gothic & Horror"]),
        ("The Count of Monte Cristo", "Alexandre Dumas", "SAMPLE-0004", 45.00m, 2, "Wrongly imprisoned, Edmond Dantès plans his revenge.", ["Classics", "Adventure"]),
        ("Crime and Punishment", "Fyodor Dostoevsky", "SAMPLE-0005", 34.90m, 3, "A student commits a murder and wrestles with guilt.", ["Classics", "Psychological"]),
        ("Jane Eyre", "Charlotte Brontë", "SAMPLE-0006", 27.50m, 4, "An orphan governess finds independence and love.", ["Classics", "Romance", "Gothic & Horror"]),
        ("The Picture of Dorian Gray", "Oscar Wilde", "SAMPLE-0007", 22.00m, 6, "A portrait ages while its subject stays young.", ["Classics", "Gothic & Horror", "Psychological"]),
        ("Dracula", "Bram Stoker", "SAMPLE-0008", 26.00m, 1, "A count from Transylvania travels to England.", ["Gothic & Horror"]),
        ("War and Peace", "Leo Tolstoy", "SAMPLE-0009", 55.00m, 2, "Families caught up in Napoleon's invasion of Russia.", ["Classics", "Romance"]),
        ("The Adventures of Sherlock Holmes", "Arthur Conan Doyle", "SAMPLE-0010", 31.00m, 5, "Twelve cases for the detective of Baker Street.", ["Mystery"]),
    ];

    // Adds the sample books when there are no books yet, and the sample genres when there are no genres yet,
    // linking them to whichever sample books exist (so a database seeded before genres existed gets them too).
    // Returns how many books were added.
    public static async Task<int> SeedBooksAsync(BookshopDbContext db, DateTime now)
    {
        var added = 0;

        if (!await db.Books.AnyAsync())
        {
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
            added = Books.Length;
        }

        if (!await db.Genres.AnyAsync())
        {
            var genres = Genres.ToDictionary(g => g.Name, g => new Genre
            {
                Name = g.Name,
                Slug = Genre.ToSlug(g.Name),
                Description = g.Description,
                CreatedAt = now,
                UpdatedAt = now
            });
            db.Genres.AddRange(genres.Values);

            var isbns = Books.Select(b => b.Isbn).ToList();
            var sampleBooks = await db.Books.Where(b => b.Isbn != null && isbns.Contains(b.Isbn)).ToListAsync();
            foreach (var book in sampleBooks)
            {
                foreach (var name in Books.Single(b => b.Isbn == book.Isbn).Genres)
                    db.BookGenres.Add(new BookGenre { Book = book, Genre = genres[name] });
            }

            await db.SaveChangesAsync();
        }

        return added;
    }
}
