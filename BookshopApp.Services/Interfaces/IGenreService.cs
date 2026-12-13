using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IGenreService
{
    // Ordered by name.
    Task<IReadOnlyList<GenreModel>> ListAsync();
    Task<GenreModel> GetAsync(string slug);
    // ConflictException when another genre has the same name (ignoring case) or slug;
    // BadRequestException when the name has no letters or digits.
    Task<GenreModel> CreateAsync(GenreInput input);
    Task<GenreModel> UpdateAsync(int id, GenreInput input);
    // ConflictException while any book, archived or not, uses the genre.
    Task DeleteAsync(int id);
}
