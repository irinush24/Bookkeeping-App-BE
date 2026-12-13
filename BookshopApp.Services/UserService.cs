using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class UserService(BookshopDbContext db, AdminOptions admin, INotifications notifications) : IUserService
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

        // Config only promotes; demoting is done through the role endpoint.
        var promoted = admin.IsAdminEmail(user.Email) && user.Role != UserRole.Admin;
        if (promoted)
            user.Role = UserRole.Admin;

        await db.SaveChangesAsync();

        if (promoted)
            notifications.PromotedToAdmin(user);

        return ToModel(user);
    }

    public async Task<UserModel?> GetByIdAsync(int id)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id);
        return user is null ? null : ToModel(user);
    }

    public async Task<IReadOnlyList<UserModel>> SearchAsync(string? search)
    {
        var query = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLower();
            query = query.Where(u => u.Name.ToLower().Contains(text) || u.Email.Contains(text));
        }

        var users = await query.OrderBy(u => u.Name).ThenBy(u => u.Id).ToListAsync();
        return users.Select(ToModel).ToList();
    }

    public async Task<UserModel> ChangeRoleAsync(int actingUserId, int userId, UserRole role)
    {
        // Stops an admin locking themselves out; the acting admin also guarantees at least one admin remains.
        if (actingUserId == userId)
            throw new ConflictException("You can't change your own role.");

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId)
                   ?? throw new NotFoundException($"User {userId} not found.");

        user.Role = role;
        await db.SaveChangesAsync();

        return ToModel(user);
    }

    private static UserModel ToModel(User user) =>
        new(user.Id, user.GoogleId, user.Email, user.Name, user.PictureUrl, user.Role.ToString());
}
