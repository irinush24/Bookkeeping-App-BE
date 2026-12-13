using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class GenresController(IGenreService genreService) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<GenreModel>> List() => genreService.ListAsync();

    [HttpGet("{slug}")]
    public Task<GenreModel> Get(string slug) => genreService.GetAsync(slug);

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] GenreInput input)
    {
        var genre = await genreService.CreateAsync(input);
        return CreatedAtAction(nameof(Get), new { slug = genre.Slug }, genre);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public Task<GenreModel> Update(int id, [FromBody] GenreInput input) => genreService.UpdateAsync(id, input);

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await genreService.DeleteAsync(id);
        return NoContent();
    }
}
