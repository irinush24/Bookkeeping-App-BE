namespace BookshopApp.Services.Models;

public record UserModel(int Id, string GoogleId, string Email, string Name, string? PictureUrl, string Role);
