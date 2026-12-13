using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class UserEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<int> UserIdAsync(string googleId)
    {
        var id = 0;
        await _factory.WithDbAsync(async db => id = (await db.Users.SingleAsync(u => u.GoogleId == googleId)).Id);
        return id;
    }

    private static Task<HttpResponseMessage> SetRoleAsync(HttpClient client, int userId, object role) =>
        client.PutAsJsonAsync($"/api/users/{userId}/role", new { role });

    [Fact]
    public async Task Customer_cannot_list_users()
    {
        var customer = await _factory.SignedInClientAsync("ana");

        var response = await customer.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_lists_users_ordered_by_name()
    {
        await _factory.SignedInClientAsync("zoe");
        await _factory.SignedInClientAsync("bob");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var users = await admin.GetFromJsonAsync<List<UserModel>>("/api/users");

        Assert.Equal(["bob", "mia", "zoe"], users!.Select(u => u.Name));
    }

    [Fact]
    public async Task Search_matches_name_or_email_ignoring_case()
    {
        await _factory.SignedInClientAsync("ana");
        await _factory.SignedInClientAsync("bob");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var byName = await admin.GetFromJsonAsync<List<UserModel>>("/api/users?search=ANA");
        var byEmail = await admin.GetFromJsonAsync<List<UserModel>>("/api/users?search=bob@EXAMPLE");

        Assert.Equal(["ana"], byName!.Select(u => u.Name));
        Assert.Equal(["bob"], byEmail!.Select(u => u.Name));
    }

    [Fact]
    public async Task Promoted_customer_can_use_admin_endpoints_right_away()
    {
        var customer = await _factory.SignedInClientAsync("ana");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await SetRoleAsync(admin, await UserIdAsync("ana"), "Admin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Admin", (await response.Content.ReadFromJsonAsync<UserModel>())!.Role);
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/requests")).StatusCode);
    }

    [Fact]
    public async Task Admin_can_demote_another_admin()
    {
        var other = await _factory.SignedInClientAsync("ana", admin: true);
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await SetRoleAsync(admin, await UserIdAsync("ana"), "Customer");

        Assert.Equal("Customer", (await response.Content.ReadFromJsonAsync<UserModel>())!.Role);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/requests")).StatusCode);
    }

    [Theory]
    [InlineData("Customer")]
    [InlineData("Admin")]
    public async Task Admin_cannot_change_own_role(string role)
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await SetRoleAsync(admin, await UserIdAsync("mia"), role);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_is_404()
    {
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await SetRoleAsync(admin, 9999, "Admin");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_role_is_400()
    {
        await _factory.SignedInClientAsync("ana");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await SetRoleAsync(admin, await UserIdAsync("ana"), "Owner");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Missing_role_is_400()
    {
        await _factory.SignedInClientAsync("ana");
        var admin = await _factory.SignedInClientAsync("mia", admin: true);

        var response = await admin.PutAsJsonAsync($"/api/users/{await UserIdAsync("ana")}/role", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
