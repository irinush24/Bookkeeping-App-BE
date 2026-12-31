using System.Net;
using System.Net.Http.Json;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class AuthEndpointTests : IDisposable
{
    private const string ValidToken = "valid:g-1:ana@example.com:Ana";

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public AuthEndpointTests()
    {
        _client = _factory.CreateHttpsClient();
    }

    public void Dispose() => _factory.Dispose();

    private Task<HttpResponseMessage> VerifyAsync(string token = ValidToken) =>
        _client.PostAsJsonAsync("/api/auth/verify", new { token });

    [Fact]
    public async Task Verify_with_valid_token_returns_user_and_sets_cookie()
    {
        var response = await VerifyAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserModel>();
        Assert.Equal("Customer", user!.Role);
        Assert.Equal("g-1", user.GoogleId);
        Assert.Equal("ana@example.com", user.Email);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith("bookshop.auth=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=none", cookie);
        Assert.Contains("secure", cookie);
    }

    [Fact]
    public async Task Verify_with_invalid_token_returns_401()
    {
        var response = await VerifyAsync("not-a-google-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_without_cookie_returns_401_not_redirect()
    {
        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_after_verify_returns_same_user()
    {
        var signedIn = await (await VerifyAsync()).Content.ReadFromJsonAsync<UserModel>();

        var me = await _client.GetFromJsonAsync<UserModel>("/api/auth/me");

        Assert.Equal(signedIn, me);
    }

    [Fact]
    public async Task Me_returns_role_from_database()
    {
        await VerifyAsync();
        await _factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync();
            user.Role = UserRole.Admin;
            await db.SaveChangesAsync();
        });

        var me = await _client.GetFromJsonAsync<UserModel>("/api/auth/me");

        Assert.Equal("Admin", me!.Role);
    }

    [Fact]
    public async Task Me_returns_401_when_user_deleted()
    {
        await VerifyAsync();
        await _factory.WithDbAsync(async db =>
        {
            db.Users.Remove(await db.Users.SingleAsync());
            await db.SaveChangesAsync();
        });

        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_clears_cookie()
    {
        await VerifyAsync();

        var logout = await _client.PostAsync("/api/auth/logout", null);
        var me = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Old_login_endpoint_is_gone()
    {
        var response = await _client.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Desktop_config_returns_client_id()
    {
        var response = await _client.GetAsync("/api/auth/desktop-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("test-desktop-client-id", body);
    }

    [Fact]
    public async Task Google_desktop_with_valid_code_signs_in_and_sets_cookie()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/google-desktop", new
        {
            code = ValidToken,
            codeVerifier = "test-verifier",
            redirectUri = "http://127.0.0.1:54321/callback/"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserModel>();
        Assert.Equal("ana@example.com", user!.Email);

        var me = await _client.GetFromJsonAsync<UserModel>("/api/auth/me");
        Assert.Equal(user, me);
    }

    [Fact]
    public async Task Google_desktop_rejects_non_loopback_redirect_uri()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/google-desktop", new
        {
            code = ValidToken,
            codeVerifier = "test-verifier",
            redirectUri = "https://evil.example.com/callback"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
