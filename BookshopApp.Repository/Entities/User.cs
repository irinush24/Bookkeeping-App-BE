namespace BookshopApp.Repository.Entities;

public class User
{
    public int Id { get; set; }
    public string GoogleId { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? PictureUrl { get; set; }
    public UserRole Role { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<Request> Requests { get; set; } = new List<Request>();
}
