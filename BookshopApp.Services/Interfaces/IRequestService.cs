using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IRequestService
{
    // Throws ConflictException when out of stock or the user already has a pending request or active loan for the book.
    Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type);
    // Newest first.
    Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId);
    // Only the user's own Pending requests; other users' requests answer NotFound.
    Task<RequestModel> CancelAsync(int userId, int requestId);
}
