using System.Text.Json;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;

namespace BookshopApp.Services;

public class AuthService : IAuthService
{
    private const string GoogleTokenEndpoint = "https://oauth2.googleapis.com/token";
    private static readonly HttpClient SharedHttpClient = new();

    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;

    public AuthService(IConfiguration configuration, HttpClient? httpClient = null)
    {
        _configuration = configuration;
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public string? DesktopClientId =>
        string.IsNullOrWhiteSpace(_configuration["Authentication:Google:DesktopClientId"])
            ? null
            : _configuration["Authentication:Google:DesktopClientId"];

    public async Task<GoogleValidationResult> ValidateGoogleTokenAsync(string token)
    {
        var audiences = GetAllowedAudiences();
        if (audiences.Count == 0)
            throw new InvalidOperationException("Missing configuration 'Authentication:Google:ClientId'.");

        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings()
            {
                Audience = audiences
            };

            var payload = await GoogleJsonWebSignature.ValidateAsync(token, settings);

            return ToValidationResult(payload);
        }
        catch (InvalidJwtException ex)
        {
            return new GoogleValidationResult
            {
                IsValid = false,
                ErrorMessage = $"Invalid Google token: {ex.Message}",
            };
        }
    }

    public async Task<GoogleValidationResult> ExchangeDesktopCodeAsync(string code, string codeVerifier, string redirectUri)
    {
        var desktopClientId = DesktopClientId
            ?? throw new InvalidOperationException("Missing configuration 'Authentication:Google:DesktopClientId'.");
        var desktopClientSecret = _configuration["Authentication:Google:DesktopClientSecret"];
        if (string.IsNullOrWhiteSpace(desktopClientSecret))
            throw new InvalidOperationException("Missing configuration 'Authentication:Google:DesktopClientSecret'.");

        if (!IsLoopbackRedirectUri(redirectUri))
        {
            return new GoogleValidationResult
            {
                IsValid = false,
                ErrorMessage = "Desktop redirectUri must be a loopback http://127.0.0.1 or http://localhost URI."
            };
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = code,
            ["code_verifier"] = codeVerifier,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = desktopClientId,
            ["client_secret"] = desktopClientSecret,
            ["grant_type"] = "authorization_code"
        });

        using var response = await _httpClient.PostAsync(GoogleTokenEndpoint, content);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            return new GoogleValidationResult
            {
                IsValid = false,
                ErrorMessage = $"Google token exchange failed ({(int)response.StatusCode})."
            };
        }

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("id_token", out var idTokenElement) ||
            string.IsNullOrWhiteSpace(idTokenElement.GetString()))
        {
            return new GoogleValidationResult
            {
                IsValid = false,
                ErrorMessage = "Google response did not contain an id_token."
            };
        }

        return await ValidateGoogleTokenAsync(idTokenElement.GetString()!);
    }

    private List<string> GetAllowedAudiences()
    {
        var audiences = new List<string>();
        var webClientId = _configuration["Authentication:Google:ClientId"];
        if (!string.IsNullOrWhiteSpace(webClientId))
            audiences.Add(webClientId);

        if (DesktopClientId is not null && !audiences.Contains(DesktopClientId))
            audiences.Add(DesktopClientId);

        return audiences;
    }

    public static bool IsLoopbackRedirectUri(string redirectUri) =>
        Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttp &&
        uri.IsLoopback &&
        uri.Port > 0;

    // Emails are unique and admins are promoted by email, so only accept emails Google has verified
    public static GoogleValidationResult ToValidationResult(GoogleJsonWebSignature.Payload payload)
    {
        if (!payload.EmailVerified)
        {
            return new GoogleValidationResult
            {
                IsValid = false,
                ErrorMessage = "Google account email is not verified",
            };
        }

        return new GoogleValidationResult
        {
            IsValid = true,
            Name = payload.Name,
            Email = payload.Email,
            Picture = payload.Picture,
            GoogleId = payload.Subject,
        };
    }
}
