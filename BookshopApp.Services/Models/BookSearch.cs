using System.ComponentModel.DataAnnotations;

namespace BookshopApp.Services.Models;

// Query string of GET /api/books.
public class BookSearch
{
    public const string SortTitle = "title";
    public const string SortAuthor = "author";
    public const string SortPrice = "price";
    public const string SortPriceDesc = "price_desc";
    public const string SortNewest = "newest";

    // Title, author or one of the genre names contains this text, ignoring case.
    public string? Search { get; set; }

    // Genre slug; an unknown slug simply matches nothing.
    public string? Genre { get; set; }

    // Only honoured for admins; customers never see archived books.
    public bool IncludeArchived { get; set; }

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;

    [RegularExpression("^(title|author|price|price_desc|newest)$",
        ErrorMessage = "Sort must be one of: title, author, price, price_desc, newest.")]
    public string Sort { get; set; } = SortTitle;
}
