using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IAuthService
{
    string? DesktopClientId { get; }
    Task<GoogleValidationResult> ValidateGoogleTokenAsync(string token);
    Task<GoogleValidationResult> ExchangeDesktopCodeAsync(string code, string codeVerifier, string redirectUri);
}
