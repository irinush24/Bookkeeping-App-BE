using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BookshopApp.Repository;

public static class DependencyInjection
{
    private const string ConnectionStringName = "BookshopDb";

    public static IServiceCollection AddBookshopDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                $"Missing connection string 'ConnectionStrings:{ConnectionStringName}'. " +
                $"Set it with user secrets locally or the 'ConnectionStrings__{ConnectionStringName}' environment variable in the cloud.");

        services.AddDbContext<BookshopDbContext>(options => options.UseNpgsql(connectionString));

        return services;
    }
}
