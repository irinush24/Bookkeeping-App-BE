namespace BookshopApp.Services.Models;

public record BookModel(int Id, string Title, string Author, string? Isbn, string? Description, string? CoverUrl, decimal Price, int Stock, bool IsArchived,
    IReadOnlyList<BookGenreModel> Genres);
