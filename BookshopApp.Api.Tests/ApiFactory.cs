using BookshopApp.Repository;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookshopApp.Api.Tests;

// Runs the real API with an in-memory database and a fake Google token check.
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:BookshopDb", "Host=unused-in-tests");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<BookshopDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<BookshopDbContext>>();
            services.AddDbContext<BookshopDbContext>(options => options.UseInMemoryDatabase(_databaseName));

            services.AddControllers().AddApplicationPart(typeof(ApiFactory).Assembly);

            services.RemoveAll<IAuthService>();
            services.AddSingleton<IAuthService, FakeAuthService>();
        });
    }

    // Secure cookies are only sent back over https; redirects are not followed so a 302 stays visible.
    // Sends X-Requested-With like the React app does; pass false to act like a cross-site form post.
    public HttpClient CreateHttpsClient(bool sendRequestedWith = true)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        if (sendRequestedWith)
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

        return client;
    }

    public async Task WithDbAsync(Func<BookshopDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<BookshopDbContext>());
    }

    // Token format: "valid:<googleId>:<email>:<name>"; anything else is rejected.
    private class FakeAuthService : IAuthService
    {
        public Task<GoogleValidationResult> ValidateGoogleTokenAsync(string token)
        {
            var parts = token.Split(':');

            if (parts.Length != 4 || parts[0] != "valid")
                return Task.FromResult(new GoogleValidationResult { IsValid = false, ErrorMessage = "Invalid Google token" });

            return Task.FromResult(new GoogleValidationResult
            {
                IsValid = true,
                GoogleId = parts[1],
                Email = parts[2],
                Name = parts[3]
            });
        }
    }
}
