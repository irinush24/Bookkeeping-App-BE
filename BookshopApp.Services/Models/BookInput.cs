using System.ComponentModel.DataAnnotations;

namespace BookshopApp.Services.Models;

// Stock is only used when creating a book; later changes go through restock and requests.
public record BookInput(
    [Required, MaxLength(200)] string Title,
    [Required, MaxLength(200)] string Author,
    string? Isbn,
    string? Description,
    string? CoverUrl,
    [Range(0, 100000)] decimal Price,
    [Range(0, 100000)] int Stock);
