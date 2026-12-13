using System.ComponentModel.DataAnnotations;

namespace BookshopApp.Services.Models;

public record GenreInput(
    [Required, MaxLength(50)] string Name,
    [MaxLength(500)] string? Description);
