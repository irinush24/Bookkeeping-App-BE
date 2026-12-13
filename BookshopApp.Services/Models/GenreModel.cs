namespace BookshopApp.Services.Models;

// BookCount counts books that aren't archived.
public record GenreModel(int Id, string Name, string Slug, string? Description, int BookCount);

// A genre as shown on a book.
public record BookGenreModel(int Id, string Name, string Slug);
