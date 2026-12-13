using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services;
using BookshopApp.Services.Email;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace BookshopApp.Api.Tests;

// Service-level tests for behaviour the HTTP tests can't reach with InMemory (no transactions, no real reload races).
public class RequestServiceTests
{
    [Fact]
    public async Task Approve_buy_records_price_seen_after_stock_reload()
    {
        await using var db = new BookshopDbContext(new DbContextOptionsBuilder<BookshopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var customer = new User { GoogleId = "g-1", Email = "a@example.com", Name = "Ana" };
        var book = new Book { Title = "Dune", Author = "Frank Herbert", Price = 24.99m, Stock = 1 };
        var request = new Request { User = customer, Book = book, Type = RequestType.Buy, Status = RequestStatus.Pending };
        db.Requests.Add(request);
        await db.SaveChangesAsync();
        var service = new RequestService(db, new FakeTimeProvider(), new PriceChangedDuringReload(db, newPrice: 30m),
            new Notifications(new FakeEmailOutbox(), new EmailOptions()));

        var approved = await service.ApproveAsync(adminId: customer.Id, request.Id);

        Assert.Equal(30m, approved.PurchasePrice);
    }

    // Acts like ChangeStockAsync whose reload finds that an admin changed the price meanwhile
    private class PriceChangedDuringReload(BookshopDbContext db, decimal newPrice) : IBookService
    {
        public async Task<BookModel> ChangeStockAsync(int bookId, int delta, Func<Task>? recheck = null)
        {
            var book = await db.Books.FindAsync(bookId);
            book!.Price = newPrice;
            if (recheck is not null)
                await recheck();
            book.Stock += delta;
            await db.SaveChangesAsync();
            return new BookModel(book.Id, book.Title, book.Author, book.Isbn, book.Description, book.CoverUrl, book.Price, book.Stock, book.IsArchived, []);
        }

        public Task<PagedResult<BookModel>> SearchAsync(BookSearch search, bool isAdmin) => throw new NotImplementedException();
        public Task<BookModel> GetAsync(int id, bool isAdmin) => throw new NotImplementedException();
        public Task<BookModel> ArchiveAsync(int adminId, int bookId) => throw new NotImplementedException();
        public Task<BookModel> UnarchiveAsync(int bookId) => throw new NotImplementedException();
        public Task DeleteAsync(int bookId) => throw new NotImplementedException();
        public Task<BookModel> CreateAsync(BookInput input) => throw new NotImplementedException();
        public Task<BookModel> UpdateAsync(int id, BookInput input) => throw new NotImplementedException();
        public Task<BookModel> RestockAsync(int id, int quantity) => throw new NotImplementedException();
    }
}
