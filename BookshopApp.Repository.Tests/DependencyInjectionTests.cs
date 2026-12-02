using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BookshopApp.Repository.Tests;

public class DependencyInjectionTests
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Registers_BookshopDbContext_using_Npgsql()
    {
        var services = new ServiceCollection();
        services.AddBookshopDatabase(Config(new() { ["ConnectionStrings:BookshopDb"] = "Host=localhost;Database=test" }));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookshopDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
    }

    [Fact]
    public void Throws_when_connection_string_missing()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<InvalidOperationException>(() => services.AddBookshopDatabase(Config(new())));

        Assert.Contains("ConnectionStrings:BookshopDb", ex.Message);
    }
}
