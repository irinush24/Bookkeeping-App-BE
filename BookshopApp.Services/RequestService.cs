using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class RequestService(BookshopDbContext db, TimeProvider time, IBookService bookService) : IRequestService
{
    public async Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type)
    {
        var book = await db.Books.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookId)
            ?? throw new NotFoundException("Book not found");

        if (book.Stock == 0)
            throw new ConflictException("Out of stock");

        if (await db.Requests.AnyAsync(r => r.UserId == userId && r.BookId == bookId && r.Status == RequestStatus.Pending))
            throw new ConflictException("You already have a pending request for this book");

        if (await db.Loans.AnyAsync(l => l.Request.UserId == userId && l.Request.BookId == bookId && l.ReturnedAt == null))
            throw new ConflictException("You already have this book on loan");

        var request = new Request
        {
            UserId = userId,
            BookId = bookId,
            Type = type,
            Status = RequestStatus.Pending,
            RequestedAt = time.GetUtcNow().UtcDateTime
        };
        db.Requests.Add(request);
        await db.SaveChangesAsync();

        return ToModel(await LoadAsync(request.Id));
    }

    public async Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId)
    {
        var requests = await WithDetails()
            .Where(r => r.UserId == userId)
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
        await db.SaveChangesAsync();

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
        else
            request.PurchasePrice = request.Book.Price;

        // Saves the decision and the stock change together; the recheck stops a second admin
        // approving the same request when their save is retried after a concurrency conflict
        await bookService.ChangeStockAsync(request.BookId, -1, recheck: () => EnsureStillPendingAsync(requestId));

        return ToModel(request);
    }

    public async Task<RequestModel> RejectAsync(int adminId, int requestId)
    {
        var request = await LoadPendingAsync(requestId);

        Decide(request, RequestStatus.Rejected, adminId, time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync();

        return ToModel(request);
    }

    private async Task<Request> LoadPendingAsync(int requestId)
    {
        var request = await LoadAsync(requestId);

        if (request.Status != RequestStatus.Pending)
            throw new ConflictException("This request has already been decided");

        return request;
    }

    private async Task EnsureStillPendingAsync(int requestId)
    {
        var status = await db.Requests.Where(r => r.Id == requestId).Select(r => r.Status).SingleAsync();

        if (status != RequestStatus.Pending)
            throw new ConflictException("This request has already been decided");
    }

    private static void Decide(Request request, RequestStatus status, int adminId, DateTime now)
    {
        request.Status = status;
        request.DecidedAt = now;
        request.DecidedByUserId = adminId;
    }

    private IQueryable<Request> WithDetails() =>
        db.Requests.Include(r => r.Book).Include(r => r.User).Include(r => r.Loan);

    private async Task<Request> LoadAsync(int requestId) =>
        await WithDetails().SingleOrDefaultAsync(r => r.Id == requestId)
            ?? throw new NotFoundException("Request not found");

    private static RequestModel ToModel(Request r) =>
        new(r.Id, r.BookId, r.Book.Title, r.UserId, r.User.Name, r.Type.ToString(), r.Status.ToString(),
            r.RequestedAt, r.DecidedAt, r.PurchasePrice, r.Loan?.Id);
}
