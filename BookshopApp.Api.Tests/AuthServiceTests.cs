using BookshopApp.Services;
using Google.Apis.Auth;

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

    [Fact]
    public void Unverified_email_is_rejected()
    {
        var result = AuthService.ToValidationResult(Payload(emailVerified: false));

        Assert.False(result.IsValid);
    }
}
