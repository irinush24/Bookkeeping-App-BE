using BookshopApp.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BookshopApp.Repository.Tests;

public static class ModelTestHelper
{
    // Building the model does not open a connection, so no database is needed.
    public static IModel BuildModel()
    {
        var options = new DbContextOptionsBuilder<BookshopDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        using var context = new BookshopDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }

    public static IEntityType Entity<T>() => BuildModel().FindEntityType(typeof(T))!;
}
