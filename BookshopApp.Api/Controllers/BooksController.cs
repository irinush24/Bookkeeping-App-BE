using Bookshop_App_BE.ApiModels;
using Bookshop_App_BE.Auth;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class BooksController(IBookService bookService) : ControllerBase
{
    [HttpGet]
    // Not named "search": a parameter named like a query key ("search=...") becomes a binding prefix
    public Task<PagedResult<BookModel>> Search([FromQuery] BookSearch filter) =>
        bookService.SearchAsync(filter, User.IsInRole("Admin"));

    [HttpGet("{id:int}")]
    public Task<BookModel> Get(int id) => bookService.GetAsync(id, User.IsInRole("Admin"));

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] BookInput input)
    {
        var book = await bookService.CreateAsync(input);
        return CreatedAtAction(nameof(Get), new { id = book.Id }, book);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public Task<BookModel> Update(int id, [FromBody] BookInput input) => bookService.UpdateAsync(id, input);

    // Also rejects the book's pending requests
    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/archive")]
    public Task<BookModel> Archive(int id) => bookService.ArchiveAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/unarchive")]
    public Task<BookModel> Unarchive(int id) => bookService.UnarchiveAsync(id);

    // Only books nobody ever requested; used books are archived instead
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await bookService.DeleteAsync(id);
        return NoContent();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/restock")]
    public Task<BookModel> Restock(int id, [FromBody] RestockRequest request) =>
        bookService.RestockAsync(id, request.Quantity);
}
