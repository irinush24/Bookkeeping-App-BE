using BookshopApp.Services;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;

namespace BookshopApp.Api.Tests;

public class AuthServiceTests
{
    private static GoogleJsonWebSignature.Payload Payload(bool emailVerified) => new()
    {
        Subject = "g-1",
        Email = "ana@example.com",
        EmailVerified = emailVerified,
        Name = "Ana"
    };

    [Fact]
    public void Verified_email_is_valid()
    {
        var result = AuthService.ToValidationResult(Payload(emailVerified: true));

        Assert.True(result.IsValid);
        Assert.Equal("g-1", result.GoogleId);
    }

    // A missing ClientId is a server misconfiguration, not a bad token from the user
    [Fact]
    public async Task Missing_client_id_throws()
    {
        var service = new AuthService(new ConfigurationBuilder().Build());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateGoogleTokenAsync("any-token"));
    }

    [Fact]
    public void Unverified_email_is_rejected()
    {
        var result = AuthService.ToValidationResult(Payload(emailVerified: false));

        Assert.False(result.IsValid);
    }
}
