using System.Globalization;
using System.Text;

namespace BookshopApp.Repository.Entities;

public class Genre
{
    public const int NameMaxLength = 50;
    public const int SlugMaxLength = 60;
    public const int DescriptionMaxLength = 500;

    public int Id { get; set; }

    // Unique ignoring case (checked by the service; Slug's unique index backs it up in the database).
    public string Name { get; set; } = null!;

    // URL-friendly form of Name, e.g. "science-fiction"; regenerated when Name changes.
    public string Slug { get; set; } = null!;

    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<BookGenre> BookGenres { get; set; } = new List<BookGenre>();

    // "Sci-Fi & Fantasy!" -> "sci-fi-fantasy", "Romanță" -> "romanta". Empty when the name has no letters or digits.
    public static string ToSlug(string name)
    {
        var withoutAccents = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                withoutAccents.Append(c);
        }

        var slug = new StringBuilder();
        foreach (var c in withoutAccents.ToString().ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
                slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }

        return slug.ToString().TrimEnd('-');
    }
}
