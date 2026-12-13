using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BookshopApp.Api.Tests;

public class CorsTests
{
    private static async Task<HttpResponseMessage> PreflightAsync(WebApplicationFactory<Program> factory, string origin)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/books");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        return await client.SendAsync(request);
    }

    private static string? AllowedOrigin(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;

    [Fact]
    public async Task React_dev_server_is_allowed_by_default()
    {
        using var factory = new ApiFactory();

        var response = await PreflightAsync(factory, "http://localhost:5173");

        Assert.Equal("http://localhost:5173", AllowedOrigin(response));
        Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }

    [Fact]
    public async Task Other_origins_are_not_allowed()
    {
        using var factory = new ApiFactory();

        var response = await PreflightAsync(factory, "https://evil.example");

        Assert.Null(AllowedOrigin(response));
    }

    [Fact]
    public async Task Origins_come_from_config()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(b => b.UseSetting("Cors:AllowedOrigins:0", "https://app.example"));

        var response = await PreflightAsync(factory, "https://app.example");

        Assert.Equal("https://app.example", AllowedOrigin(response));
    }
}
