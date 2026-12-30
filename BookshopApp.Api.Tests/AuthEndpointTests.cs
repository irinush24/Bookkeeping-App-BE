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
        Assert.StartsWith("__session=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=none", cookie);
        Assert.Contains("secure", cookie);
    }

    // Firebase Hosting forwards only the __session cookie, so the old name must no longer sign anyone in.
    [Fact]
    public async Task Old_cookie_name_is_ignored()
    {
        var setCookie = Assert.Single((await VerifyAsync()).Headers.GetValues("Set-Cookie"));
        var value = setCookie.Split(';')[0].Split('=', 2)[1];

        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });

        var oldName = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        oldName.Headers.Add("Cookie", $"bookshop.auth={value}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(oldName)).StatusCode);

        var newName = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        newName.Headers.Add("Cookie", $"__session={value}");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(newName)).StatusCode);
    }

    // Cloud Run has no lasting disk: the cookie's encryption keys must be saved in the database.
    [Fact]
    public async Task Keys_are_stored_in_the_database()
    {
        (await VerifyAsync()).EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db => Assert.True(await db.DataProtectionKeys.CountAsync() >= 1));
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
}
