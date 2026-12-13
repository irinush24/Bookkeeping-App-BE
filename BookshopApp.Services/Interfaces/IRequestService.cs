using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IRequestService
{
    // Throws ConflictException when out of stock or the user already has a pending request or active loan for the book.
    // Borrow only: also when the user has an overdue loan, or 3 active loans + pending borrow requests.
    Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type);
    // Newest first; optional filters. Purchase history = type Buy, status Approved.
    Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId, RequestType? type = null, RequestStatus? status = null);
    // Only the user's own Pending requests; other users' requests answer NotFound.
    Task<RequestModel> CancelAsync(int userId, int requestId);
    // Admin queue, oldest first.
    Task<IReadOnlyList<RequestModel>> GetByStatusAsync(RequestStatus status);
    // Pending only. Takes one copy from stock; Borrow creates a loan, Buy records the price paid.
    // Borrow is refused (ConflictException) when the requester is overdue or already has 3 active loans.
    Task<RequestModel> ApproveAsync(int adminId, int requestId);
    // Pending only; stock is untouched.
    Task<RequestModel> RejectAsync(int adminId, int requestId);
}
