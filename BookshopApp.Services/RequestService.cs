using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class RequestService(BookshopDbContext db, TimeProvider time, IBookService bookService, INotifications notifications)
    : IRequestService
{
    public async Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type, int quantity = 1)
    {
        if (type == RequestType.Borrow && quantity != 1)
            throw new BadRequestException("A loan is always for one copy");

        var book = await db.Books.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookId)
            ?? throw new NotFoundException("Book not found");

        if (book.IsArchived)
            throw new ConflictException("This book is no longer available");

        if (book.Stock == 0)
            throw new ConflictException("Out of stock");

        if (book.Stock < quantity)
            throw new ConflictException($"Only {book.Stock} copies left");

        if (await db.Requests.AnyAsync(r => r.UserId == userId && r.BookId == bookId && r.Status == RequestStatus.Pending))
            throw new ConflictException("You already have a pending request for this book");

        if (await db.Loans.AnyAsync(l => l.Request.UserId == userId && l.Request.BookId == bookId && l.ReturnedAt == null))
            throw new ConflictException("You already have this book on loan");

        if (type == RequestType.Borrow)
            await EnsureCanBorrowAsync(userId, countPendingRequests: true);

        var request = new Request
        {
            UserId = userId,
            BookId = bookId,
            Type = type,
            Quantity = quantity,
            Status = RequestStatus.Pending,
            RequestedAt = time.GetUtcNow().UtcDateTime
        };
        db.Requests.Add(request);
        await db.SaveChangesAsync();

        return ToModel(await LoadAsync(request.Id));
    }

    public async Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId, RequestType? type = null, RequestStatus? status = null)
    {
        var query = WithDetails().Where(r => r.UserId == userId);

        if (type is not null)
            query = query.Where(r => r.Type == type);
        if (status is not null)
            query = query.Where(r => r.Status == status);

        var requests = await query
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .ToListAsync();

        return requests.Select(ToModel).ToList();
    }

    public async Task<RequestModel> CancelAsync(int userId, int requestId)
    {
        var request = await LoadAsync(requestId);

        if (request.UserId != userId)
            throw new NotFoundException("Request not found");

        if (request.Status != RequestStatus.Pending)
            throw new ConflictException("Only pending requests can be cancelled");

        request.Status = RequestStatus.Cancelled;
        await SaveDecisionAsync();

        return ToModel(request);
    }

    public async Task<IReadOnlyList<RequestModel>> GetByStatusAsync(RequestStatus status)
    {
        var requests = await WithDetails()
            .Where(r => r.Status == status)
            .OrderBy(r => r.RequestedAt).ThenBy(r => r.Id)
            .ToListAsync();

        return requests.Select(ToModel).ToList();
    }

    public async Task<RequestModel> ApproveAsync(int adminId, int requestId)
    {
        var request = await LoadPendingAsync(requestId);
        var now = time.GetUtcNow().UtcDateTime;

        Decide(request, RequestStatus.Approved, adminId, now);
        if (request.Type == RequestType.Borrow)
            request.Loan = new Loan { BorrowedAt = now, DueAt = now.AddDays(Loan.DefaultLoanDays) };

        // Saves the decision and the stock change together. The recheck runs after each reload of the book:
        // it stops a second admin approving the same request on a retry, and takes the price as it is now
        try
        {
            await bookService.ChangeStockAsync(request.BookId, -request.Quantity, recheck: async () =>
            {
                await EnsureStillPendingAsync(requestId);
                if (request.Type == RequestType.Borrow)
                    await EnsureCanBorrowAsync(request.UserId, countPendingRequests: false);
                // request.Book was just reloaded by ChangeStockAsync, so this sees an archive made meanwhile
                if (request.Book.IsArchived)
                    throw new ConflictException("This book is no longer available");
                if (request.Type == RequestType.Buy)
                    request.PurchasePrice = request.Book.Price;
            });
        }
        catch (DbUpdateException)
        {
            // Another admin approved first and our Loan insert hit the unique RequestId index
            if (await IsDecidedAsync(requestId))
                throw new ConflictException("This request has already been decided");
            throw;
        }

        notifications.RequestApproved(request);
        return ToModel(request);
    }

    public async Task<RequestModel> RejectAsync(int adminId, int requestId)
    {
        var request = await LoadPendingAsync(requestId);

        Decide(request, RequestStatus.Rejected, adminId, time.GetUtcNow().UtcDateTime);
        await SaveDecisionAsync();
        notifications.RequestRejected(request, bookArchived: false);

        return ToModel(request);
    }

    private async Task<Request> LoadPendingAsync(int requestId)
    {
        var request = await LoadAsync(requestId);

        if (request.Status != RequestStatus.Pending)
            throw new ConflictException("This request has already been decided");

        return request;
    }

    // The request's xmin changed since we loaded it: someone else cancelled or decided it first
    private async Task SaveDecisionAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This request has already been decided");
        }
    }

    // No new borrows while a book is overdue, and at most Loan.MaxActiveLoans books out at once.
    // When asking, pending Borrow requests count too, so approving them all can't go over the limit.
    private async Task EnsureCanBorrowAsync(int userId, bool countPendingRequests)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var activeLoans = db.Loans.Where(l => l.Request.UserId == userId && l.ReturnedAt == null);

        if (await activeLoans.AnyAsync(l => (l.ReturnRequestedAt ?? now) > l.DueAt))
            throw new ConflictException("Return your overdue books before borrowing more");

        var held = await activeLoans.CountAsync();
        if (countPendingRequests)
            held += await db.Requests.CountAsync(r =>
                r.UserId == userId && r.Type == RequestType.Borrow && r.Status == RequestStatus.Pending);

        if (held >= Loan.MaxActiveLoans)
            throw new ConflictException(countPendingRequests
                ? $"You can have at most {Loan.MaxActiveLoans} books on loan, including pending borrow requests"
                : $"This customer already has {Loan.MaxActiveLoans} books on loan");
    }

    private async Task EnsureStillPendingAsync(int requestId)
    {
        if (await IsDecidedAsync(requestId))
            throw new ConflictException("This request has already been decided");
    }

    // Reads the saved status, not the tracked copy this request may already have changed
    private Task<bool> IsDecidedAsync(int requestId) =>
        db.Requests.Where(r => r.Id == requestId).Select(r => r.Status != RequestStatus.Pending).SingleAsync();

    private static void Decide(Request request, RequestStatus status, int adminId, DateTime now)
    {
        request.Status = status;
        request.DecidedAt = now;
        request.DecidedByUserId = adminId;
    }

    private IQueryable<Request> WithDetails() =>
        db.Requests.Include(r => r.Book).Include(r => r.User).Include(r => r.Loan).Include(r => r.Refunds);

    private async Task<Request> LoadAsync(int requestId) =>
        await WithDetails().SingleOrDefaultAsync(r => r.Id == requestId)
            ?? throw new NotFoundException("Request not found");

    private static RequestModel ToModel(Request r) =>
        new(r.Id, r.BookId, r.Book.Title, r.UserId, r.User.Name, r.Type.ToString(), r.Status.ToString(),
            r.RequestedAt, r.DecidedAt, r.PurchasePrice, r.Loan?.Id,
            r.Quantity,
            r.PurchasePrice * r.Quantity,
            r.Refunds.FirstOrDefault(f => f.Status == RequestStatus.Approved)?.DecidedAt);
}
