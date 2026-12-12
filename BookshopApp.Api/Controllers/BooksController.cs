using Bookshop_App_BE.ApiModels;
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
    public Task<IReadOnlyList<BookModel>> Search([FromQuery] string? search) => bookService.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<BookModel> Get(int id) => bookService.GetAsync(id);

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

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/restock")]
    public Task<BookModel> Restock(int id, [FromBody] RestockRequest request) =>
        bookService.RestockAsync(id, request.Quantity);
}
