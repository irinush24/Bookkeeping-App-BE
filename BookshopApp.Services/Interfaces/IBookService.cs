using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IBookService
{
    // Title or author contains the search text, ignoring case.
    Task<IReadOnlyList<BookModel>> SearchAsync(string? search);
    Task<BookModel> GetAsync(int id);
    Task<BookModel> CreateAsync(BookInput input);
    // Stock in the input is ignored.
    Task<BookModel> UpdateAsync(int id, BookInput input);
    Task<BookModel> RestockAsync(int id, int quantity);
    // Adds delta to the stock and saves, together with any other tracked changes;
    // throws ConflictException when stock would go below 0.
    // recheck runs before every save attempt so callers can re-verify their own rules after a concurrency retry.
    Task<BookModel> ChangeStockAsync(int bookId, int delta, Func<Task>? recheck = null);
}
