using BookshopApp.Repository;
using BookshopApp.Services;
using BookshopApp.Services.Email;
using BookshopApp.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Api.Tests;

public class UserServiceTests
{
    private readonly BookshopDbContext _db = new(new DbContextOptionsBuilder<BookshopDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static Notifications Notify => new(new FakeEmailOutbox(), new EmailOptions());

    private UserService Service => new(_db, new AdminOptions(), Notify);

    private UserService WithAdmins(params string[] emails) => new(_db, new AdminOptions { Emails = emails }, Notify);

    private static GoogleValidationResult Google(string googleId = "g-1", string email = "ana@example.com",
        string name = "Ana", string? picture = "https://pic/1") => new()
    {
        IsValid = true,
        GoogleId = googleId,
        Email = email,
        Name = name,
        Picture = picture
    };

    [Fact]
    public async Task Creates_new_user_as_Customer()
    {
        var user = await Service.SignInWithGoogleAsync(Google());

        Assert.Equal("Customer", user.Role);
        Assert.Equal("g-1", user.GoogleId);
        Assert.Equal(1, await _db.Users.CountAsync());
    }

    [Fact]
    public async Task Second_sign_in_returns_same_user()
    {
        var first = await Service.SignInWithGoogleAsync(Google());
        var second = await Service.SignInWithGoogleAsync(Google());

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await _db.Users.CountAsync());
    }

    [Fact]
    public async Task Sign_in_updates_name_and_picture()
    {
        await Service.SignInWithGoogleAsync(Google());
        var updated = await Service.SignInWithGoogleAsync(Google(name: "Ana Maria", picture: "https://pic/2"));

        Assert.Equal("Ana Maria", updated.Name);
        Assert.Equal("https://pic/2", updated.PictureUrl);
    }

    [Fact]
    public async Task Email_is_stored_lowercase()
    {
        var user = await Service.SignInWithGoogleAsync(Google(email: "Foo@X.com"));

        Assert.Equal("foo@x.com", user.Email);
        Assert.Equal("foo@x.com", (await _db.Users.SingleAsync()).Email);
    }

    [Fact]
    public async Task GetByIdAsync_returns_null_for_unknown_id()
    {
        Assert.Null(await Service.GetByIdAsync(42));
    }

    [Fact]
    public async Task Listed_email_signs_in_as_Admin()
    {
        var user = await WithAdmins("ANA@example.com ").SignInWithGoogleAsync(Google());

        Assert.Equal("Admin", user.Role);
    }

    [Fact]
    public async Task Unlisted_email_stays_Customer()
    {
        var user = await WithAdmins("someone@example.com").SignInWithGoogleAsync(Google());

        Assert.Equal("Customer", user.Role);
    }

    [Fact]
    public async Task Removing_email_from_list_does_not_demote()
    {
        await WithAdmins("ana@example.com").SignInWithGoogleAsync(Google());

        var user = await WithAdmins().SignInWithGoogleAsync(Google());

        Assert.Equal("Admin", user.Role);
    }
}
