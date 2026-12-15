//god has forsaken us
using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository.Tests;

public class BookModelTests
{
    private readonly Microsoft.EntityFrameworkCore.Metadata.IEntityType _book = ModelTestHelper.Entity<Book>();

    [Fact]
    public void Book_Price_is_numeric_10_2()
    {
        Assert.Equal("numeric(10,2)", _book.FindProperty(nameof(Book.Price))!.GetColumnType());
    }

    [Fact]
    public void Book_Stock_has_non_negative_check()
    {
        var check = Assert.Single(_book.GetCheckConstraints());

        Assert.Equal("CK_Books_Stock_NonNegative", check.Name);
        Assert.Equal("\"Stock\" >= 0", check.Sql);
    }

    [Fact]
    public void Book_Version_is_xmin_concurrency_token()
    {
        var version = _book.FindProperty(nameof(Book.Version))!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal("xmin", version.GetColumnName());
    }

    [Fact]
    public void Book_Isbn_is_unique()
    {
        Assert.Contains(_book.GetIndexes(),
            i => i.IsUnique && i.Properties.Single().Name == nameof(Book.Isbn));
    }

    [Theory]
    [InlineData(typeof(User))]
    [InlineData(typeof(Book))]
    public void CreatedAt_defaults_to_now(Type entityType)
    {
        var entity = ModelTestHelper.BuildModel().FindEntityType(entityType)!;

        Assert.Equal("now()", entity.FindProperty("CreatedAt")!.GetDefaultValueSql());
    }

    [Theory]
    [InlineData(typeof(User), "GoogleId")]
    [InlineData(typeof(User), "Email")]
    [InlineData(typeof(User), "Name")]
    [InlineData(typeof(Book), "Title")]
    [InlineData(typeof(Book), "Author")]
    public void Required_text_columns_are_required(Type entityType, string property)
    {
        var entity = ModelTestHelper.BuildModel().FindEntityType(entityType)!;

        Assert.False(entity.FindProperty(property)!.IsNullable);
    }
}
