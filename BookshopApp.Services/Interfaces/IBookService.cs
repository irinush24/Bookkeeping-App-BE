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
    // Adds delta to the stock and saves; throws ConflictException when stock would go below 0.
    Task<BookModel> ChangeStockAsync(int bookId, int delta);
}
