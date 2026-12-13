using BookshopApp.Repository.Entities;
using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IRefundService
{
    // Own approved purchase only (others NotFound), within 14 days of its approval,
    // and no other refund for it pending or approved (ConflictException otherwise).
    Task<RefundModel> CreateAsync(int userId, int purchaseId, string? reason);
    // Newest first.
    Task<IReadOnlyList<RefundModel>> GetForUserAsync(int userId);
    // Own Pending refunds only.
    Task<RefundModel> CancelAsync(int userId, int refundId);
    // Admin queue, oldest first.
    Task<IReadOnlyList<RefundModel>> GetByStatusAsync(RequestStatus status);
    // Pending only: puts every copy back in stock and records the total paid as the amount.
    Task<RefundModel> ApproveAsync(int adminId, int refundId);
    // Pending only; stock untouched.
    Task<RefundModel> RejectAsync(int adminId, int refundId);
}
