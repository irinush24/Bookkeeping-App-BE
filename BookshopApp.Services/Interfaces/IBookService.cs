using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IBookService
{
    // Filters, sorts and pages the catalog; see BookSearch for the options.
    Task<PagedResult<BookModel>> SearchAsync(BookSearch search, bool isAdmin);
    // Archived books are NotFound for customers.
    Task<BookModel> GetAsync(int id, bool isAdmin);
    Task<BookModel> CreateAsync(BookInput input);
    // Stock in the input is ignored.
    Task<BookModel> UpdateAsync(int id, BookInput input);
    Task<BookModel> RestockAsync(int id, int quantity);
    // Hides the book from customers and rejects its pending requests (decided by adminId). Idempotent.
    Task<BookModel> ArchiveAsync(int adminId, int bookId);
    Task<BookModel> UnarchiveAsync(int bookId);
    // Only for books never requested (any status); others are ConflictException: archive them instead.
    Task DeleteAsync(int bookId);
    // Adds delta to the stock and saves, together with any other tracked changes;
    // throws ConflictException when stock would go below 0.
    // recheck runs before every save attempt so callers can re-verify their own rules after a concurrency retry.
    Task<BookModel> ChangeStockAsync(int bookId, int delta, Func<Task>? recheck = null);
}
