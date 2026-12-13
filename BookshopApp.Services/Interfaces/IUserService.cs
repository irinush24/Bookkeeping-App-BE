using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IUserService
{
    // Finds the user by Google id or creates them as a Customer, refreshing their profile.
    Task<UserModel> SignInWithGoogleAsync(GoogleValidationResult google);
    Task<UserModel?> GetByIdAsync(int id);

    // Name or email contains the text (case-insensitive), ordered by name.
    Task<IReadOnlyList<UserModel>> SearchAsync(string? search);

    // NotFoundException for an unknown user; ConflictException when admins try to change their own role.
    Task<UserModel> ChangeRoleAsync(int actingUserId, int userId, UserRole role);
}
