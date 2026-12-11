using System.Net;
using System.Net.Http.Json;
using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class AuthorizationTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public AuthorizationTests()
    {
        _client = _factory.CreateHttpsClient();
    }

    public void Dispose() => _factory.Dispose();

    private Task SignInAsync() =>
        _client.PostAsJsonAsync("/api/auth/verify", new { token = "valid:g-1:ana@example.com:Ana" });

    private Task SetRoleAsync(UserRole role) => _factory.WithDbAsync(async db =>
    {
        (await db.Users.SingleAsync()).Role = role;
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task Customer_is_forbidden_from_admin_endpoint()
    {
        await SignInAsync();

        var response = await _client.GetAsync("/api/test-only/admin");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Promotion_in_database_applies_without_signing_in_again()
    {
        await SignInAsync();
        await SetRoleAsync(UserRole.Admin);

        var response = await _client.GetAsync("/api/test-only/admin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Demotion_in_database_revokes_admin_access()
    {
        // Sign in again after promotion so the cookie itself carries the Admin role
        await SignInAsync();
        await SetRoleAsync(UserRole.Admin);
        await SignInAsync();
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/test-only/admin")).StatusCode);
        await SetRoleAsync(UserRole.Customer);

        var response = await _client.GetAsync("/api/test-only/admin");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Deleted_user_is_rejected_on_any_endpoint()
    {
        await SignInAsync();
        await _factory.WithDbAsync(async db =>
        {
            db.Users.Remove(await db.Users.SingleAsync());
            await db.SaveChangesAsync();
        });

        var response = await _client.GetAsync("/api/test-only/user");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unsafe_request_without_requested_with_header_is_rejected()
    {
        var crossSite = _factory.CreateHttpsClient(sendRequestedWith: false);

        var response = await crossSite.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Safe_request_without_requested_with_header_is_allowed()
    {
        var crossSite = _factory.CreateHttpsClient(sendRequestedWith: false);

        var response = await crossSite.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
