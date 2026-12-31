using System.Net.Http.Json;
using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services;
using BookshopApp.Services.Email;
using BookshopApp.Services.Interfaces;
using Bookshop_App_BE.Email;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace BookshopApp.Api.Tests;

// Runs the real API with an in-memory database and a fake Google token check.
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = Guid.NewGuid().ToString();

    // Each host otherwise watches the appsettings files; with many test hosts that exhausts
    // the OS limit on file watchers (inotify on Linux) and tests fail at random.
    static ApiFactory() => Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:BookshopDb", "Host=unused-in-tests");
        // Tests add their own books; sample data would change counts and search results.
        builder.UseSetting("Seed:SampleBooks", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<BookshopDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<BookshopDbContext>>();
            services.AddDbContext<BookshopDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName).AddInterceptors(_concurrentWriter));

            services.AddControllers().AddApplicationPart(typeof(ApiFactory).Assembly);

            services.RemoveAll<IAuthService>();
            services.AddSingleton<IAuthService, FakeAuthService>();

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);

            // Emails are recorded, not sent; tests run the reminder check themselves with the fake clock
            services.RemoveAll<IEmailOutbox>();
            services.AddSingleton<IEmailOutbox>(Emails);
            RemoveHostedService<EmailDeliveryWorker>(services);
            RemoveHostedService<LoanReminderWorker>(services);
        });
    }

    private static void RemoveHostedService<T>(IServiceCollection services) where T : IHostedService
    {
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(T)).ToList())
            services.Remove(descriptor);
    }

    public FakeEmailOutbox Emails { get; } = new();

    public async Task<int> RunLoanRemindersAsync()
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ILoanReminderService>().SendRemindersAsync();
    }

    // Tests move the clock with Time.Advance(...)
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    // Signs in a new client as the given Google user; admins are promoted in the database afterwards.
    public async Task<HttpClient> SignedInClientAsync(string googleId, bool admin = false)
    {
        var client = CreateHttpsClient();
        var response = await client.PostAsJsonAsync("/api/auth/verify", new { token = $"valid:{googleId}:{googleId}@example.com:{googleId}" });
        response.EnsureSuccessStatusCode();

        if (admin)
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(u => u.GoogleId == googleId)).Role = UserRole.Admin;
                await db.SaveChangesAsync();
            });
        }

        return client;
    }

    // The customer flags the return and an admin accepts it: the loan is closed and the copy is back.
    public async Task ReturnLoanAsync(HttpClient customer, int loanId)
    {
        (await customer.PostAsync($"/api/loans/{loanId}/return", null)).EnsureSuccessStatusCode();
        var admin = await SignedInClientAsync("admin", admin: true);
        (await admin.PostAsync($"/api/loans/{loanId}/accept-return", null)).EnsureSuccessStatusCode();
    }

    public async Task<int> AddBookAsync(string title = "Dune", int stock = 1, decimal price = 10m)
    {
        var book = new Book { Title = title, Author = "Author of " + title, Price = price, Stock = stock };
        await WithDbAsync(async db =>
        {
            db.Books.Add(book);
            await db.SaveChangesAsync();
        });
        return book.Id;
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

    private readonly ConcurrentWriter _concurrentWriter = new();

    // Runs the change in its own DbContext just before the API's next save, as if another user saved first.
    // InMemory doesn't generate xmin, so the change must bump Version itself to make the API's save conflict.
    public void BeforeNextSave(Func<BookshopDbContext, Task> change) =>
        _concurrentWriter.Pending = () => WithDbAsync(change);

    private class ConcurrentWriter : SaveChangesInterceptor
    {
        public Func<Task>? Pending { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Cleared before running so the concurrent writer's own save doesn't trigger it again
            var pending = Pending;
            Pending = null;
            if (pending is not null)
                await pending();

            return result;
        }
    }

    public async Task WithDbAsync(Func<BookshopDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<BookshopDbContext>());
    }

    // Token format: "valid:<googleId>:<email>:<name>"; anything else is rejected.
    private class FakeAuthService : IAuthService
    {
        public string? DesktopClientId => "test-desktop-client-id";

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

        public Task<GoogleValidationResult> ExchangeDesktopCodeAsync(string code, string codeVerifier, string redirectUri)
        {
            if (string.IsNullOrWhiteSpace(codeVerifier) || !AuthService.IsLoopbackRedirectUri(redirectUri))
                return Task.FromResult(new GoogleValidationResult { IsValid = false, ErrorMessage = "Invalid desktop OAuth request" });

            return ValidateGoogleTokenAsync(code);
        }
    }
}
