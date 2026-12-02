using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IUserService
{
    // Finds the user by Google id or creates them as a Customer, refreshing their profile.
    Task<UserModel> SignInWithGoogleAsync(GoogleValidationResult google);
    Task<UserModel?> GetByIdAsync(int id);
}
