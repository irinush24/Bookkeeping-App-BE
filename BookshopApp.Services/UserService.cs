using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class UserService(BookshopDbContext db) : IUserService
{
    public async Task<UserModel> SignInWithGoogleAsync(GoogleValidationResult google)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.GoogleId == google.GoogleId);

        if (user is null)
        {
            user = new User { GoogleId = google.GoogleId!, Role = UserRole.Customer };
            db.Users.Add(user);
        }

        user.Email = google.Email!.ToLowerInvariant();
        user.Name = google.Name ?? user.Email;
        user.PictureUrl = google.Picture;

        await db.SaveChangesAsync();

        return ToModel(user);
    }

    public async Task<UserModel?> GetByIdAsync(int id)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id);
        return user is null ? null : ToModel(user);
    }

    private static UserModel ToModel(User user) =>
        new(user.Id, user.GoogleId, user.Email, user.Name, user.PictureUrl, user.Role.ToString());
}
