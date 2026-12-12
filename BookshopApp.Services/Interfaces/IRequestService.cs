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
    // Admin queue, oldest first.
    Task<IReadOnlyList<RequestModel>> GetByStatusAsync(RequestStatus status);
    // Pending only. Takes one copy from stock; Borrow creates a loan, Buy records the price paid.
    Task<RequestModel> ApproveAsync(int adminId, int requestId);
    // Pending only; stock is untouched.
    Task<RequestModel> RejectAsync(int adminId, int requestId);
}
