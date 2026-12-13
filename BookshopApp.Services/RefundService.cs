using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class RefundService(BookshopDbContext db, TimeProvider time, IBookService bookService, INotifications notifications)
    : IRefundService
{
    private const string AlreadyDecided = "This refund has already been decided";

    public async Task<RefundModel> CreateAsync(int userId, int purchaseId, string? reason)
    {
        var purchase = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == purchaseId && r.UserId == userId)
            ?? throw new NotFoundException("Purchase not found");

        if (purchase.Type != RequestType.Buy || purchase.Status != RequestStatus.Approved || purchase.DecidedAt is null)
            throw new ConflictException("Only approved purchases can be refunded");

        var now = time.GetUtcNow().UtcDateTime;
        if (now > purchase.DecidedAt.Value.AddDays(Refund.WindowDays))
            throw new ConflictException($"Refunds are only possible within {Refund.WindowDays} days of the purchase");

        if (await HasLiveRefundAsync(purchaseId))
            throw new ConflictException("This purchase already has a pending or approved refund");

        var refund = new Refund
        {
            PurchaseId = purchaseId,
            Status = RequestStatus.Pending,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            RequestedAt = now
        };
        db.Refunds.Add(refund);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two refund requests for the same purchase at once: the filtered unique index stops the second
            db.Entry(refund).State = EntityState.Detached;
            if (await HasLiveRefundAsync(purchaseId))
                throw new ConflictException("This purchase already has a pending or approved refund");
            throw;
        }

        return ToModel(await LoadAsync(refund.Id));
    }

    public async Task<IReadOnlyList<RefundModel>> GetForUserAsync(int userId)
    {
        var refunds = await WithDetails()
            .Where(r => r.Purchase.UserId == userId)
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .ToListAsync();

        return refunds.Select(ToModel).ToList();
    }

    public async Task<RefundModel> CancelAsync(int userId, int refundId)
    {
        var refund = await LoadAsync(refundId);

        if (refund.Purchase.UserId != userId)
            throw new NotFoundException("Refund not found");

        EnsurePending(refund);
        refund.Status = RequestStatus.Cancelled;
        await SaveDecisionAsync();

        return ToModel(refund);
    }

    public async Task<IReadOnlyList<RefundModel>> GetByStatusAsync(RequestStatus status)
    {
        var refunds = await WithDetails()
            .Where(r => r.Status == status)
            .OrderBy(r => r.RequestedAt).ThenBy(r => r.Id)
            .ToListAsync();

        return refunds.Select(ToModel).ToList();
    }

    public async Task<RefundModel> ApproveAsync(int adminId, int refundId)
    {
        var refund = await LoadAsync(refundId);
        EnsurePending(refund);

        Decide(refund, RequestStatus.Approved, adminId);
        refund.Amount = refund.Purchase.PurchasePrice * refund.Purchase.Quantity;

        // The whole purchase comes back: every copy, and the total paid.
        // Saves the decision and the stock change together. If another admin decided the refund meanwhile,
        // the save conflicts on the refund's xmin; the retry's recheck then sees it is no longer pending
        await bookService.ChangeStockAsync(refund.Purchase.BookId, +refund.Purchase.Quantity, recheck: async () =>
        {
            if (await IsDecidedAsync(refundId))
                throw new ConflictException(AlreadyDecided);
        });

        notifications.RefundDecided(refund);
        return ToModel(refund);
    }

    public async Task<RefundModel> RejectAsync(int adminId, int refundId)
    {
        var refund = await LoadAsync(refundId);
        EnsurePending(refund);

        Decide(refund, RequestStatus.Rejected, adminId);
        await SaveDecisionAsync();
        notifications.RefundDecided(refund);

        return ToModel(refund);
    }

    private Task<bool> HasLiveRefundAsync(int purchaseId) =>
        db.Refunds.AnyAsync(r => r.PurchaseId == purchaseId &&
                                 (r.Status == RequestStatus.Pending || r.Status == RequestStatus.Approved));

    private static void EnsurePending(Refund refund)
    {
        if (refund.Status != RequestStatus.Pending)
            throw new ConflictException(AlreadyDecided);
    }

    private void Decide(Refund refund, RequestStatus status, int adminId)
    {
        refund.Status = status;
        refund.DecidedAt = time.GetUtcNow().UtcDateTime;
        refund.DecidedByUserId = adminId;
    }

    // Reads the saved status, not the tracked copy this request may already have changed
    private Task<bool> IsDecidedAsync(int refundId) =>
        db.Refunds.Where(r => r.Id == refundId).Select(r => r.Status != RequestStatus.Pending).SingleAsync();

    // The refund's xmin changed since we loaded it: someone else cancelled or decided it first
    private async Task SaveDecisionAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(AlreadyDecided);
        }
    }

    private IQueryable<Refund> WithDetails() =>
        db.Refunds
            .Include(r => r.Purchase).ThenInclude(p => p.Book)
            .Include(r => r.Purchase).ThenInclude(p => p.User);

    private async Task<Refund> LoadAsync(int refundId) =>
        await WithDetails().SingleOrDefaultAsync(r => r.Id == refundId)
            ?? throw new NotFoundException("Refund not found");

    private static RefundModel ToModel(Refund r) =>
        new(r.Id, r.PurchaseId, r.Purchase.BookId, r.Purchase.Book.Title, r.Purchase.UserId, r.Purchase.User.Name,
            r.Status.ToString(), r.Reason, r.RequestedAt, r.DecidedAt, r.Amount);
}
