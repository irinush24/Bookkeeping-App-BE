using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BookshopApp.Repository.Tests;

public class GenreModelTests
{
    private readonly IEntityType _genre = ModelTestHelper.Entity<Genre>();
    private readonly IEntityType _bookGenre = ModelTestHelper.Entity<BookGenre>();

    [Fact]
    public void Tables_are_Genres_and_BookGenres()
    {
        Assert.Equal("Genres", _genre.GetTableName());
        Assert.Equal("BookGenres", _bookGenre.GetTableName());
    }

    [Theory]
    [InlineData(nameof(Genre.Name), 50, false)]
    [InlineData(nameof(Genre.Slug), 60, false)]
    [InlineData(nameof(Genre.Description), 500, true)]
    public void Genre_text_columns_have_limits(string property, int maxLength, bool nullable)
    {
        var column = _genre.FindProperty(property)!;

        Assert.Equal(maxLength, column.GetMaxLength());
        Assert.Equal(nullable, column.IsNullable);
    }

    [Fact]
    public void Genre_Slug_is_unique()
    {
        Assert.Contains(_genre.GetIndexes(),
            i => i.IsUnique && i.Properties.Single().Name == nameof(Genre.Slug));
    }

    [Theory]
    [InlineData(nameof(Genre.CreatedAt))]
    [InlineData(nameof(Genre.UpdatedAt))]
    public void Genre_timestamps_default_to_now(string property)
    {
        Assert.Equal("now()", _genre.FindProperty(property)!.GetDefaultValueSql());
    }

    [Fact]
    public void BookGenre_key_is_book_and_genre()
    {
        var key = _bookGenre.FindPrimaryKey()!;

        Assert.Equal([nameof(BookGenre.BookId), nameof(BookGenre.GenreId)], key.Properties.Select(p => p.Name));
    }

    [Fact]
    public void A_genre_in_use_cannot_be_deleted()
    {
        var fk = _bookGenre.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(Genre));

        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    [Fact]
    public void Books_can_be_found_by_genre_quickly()
    {
        // The key starts with BookId, so looking up by GenreId needs its own index
        Assert.Contains(_bookGenre.GetIndexes(), i => i.Properties.Single().Name == nameof(BookGenre.GenreId));
    }

    [Theory]
    [InlineData("Science Fiction", "science-fiction")]
    [InlineData("  Sci-Fi & Fantasy!  ", "sci-fi-fantasy")]
    [InlineData("Romanță", "romanta")]
    [InlineData("Non--fiction", "non-fiction")]
    [InlineData("!!!", "")]
    public void Slug_is_lowercase_words_joined_by_dashes(string name, string slug)
    {
        Assert.Equal(slug, Genre.ToSlug(name));
    }
}
