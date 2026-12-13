using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IRequestService
{
    // Throws ConflictException when out of stock or the user already has a pending request or active loan for the book.
    // Borrow only: also when the user has an overdue loan, or 3 active loans + pending borrow requests.
    // Quantity is for Buy (more copies than in stock → ConflictException); Borrow must be 1 (BadRequestException).
    Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type, int quantity = 1);
    // Newest first; optional filters. Purchase history = type Buy, status Approved.
    Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId, RequestType? type = null, RequestStatus? status = null);
    // Only the user's own Pending requests; other users' requests answer NotFound.
    Task<RequestModel> CancelAsync(int userId, int requestId);
    // Admin queue, oldest first.
    Task<IReadOnlyList<RequestModel>> GetByStatusAsync(RequestStatus status);
    // Pending only. Takes the requested copies from stock; Borrow creates a loan, Buy records the price paid.
    // Borrow is refused (ConflictException) when the requester is overdue or already has 3 active loans.
    Task<RequestModel> ApproveAsync(int adminId, int requestId);
    // Pending only; stock is untouched.
    Task<RequestModel> RejectAsync(int adminId, int requestId);
}
