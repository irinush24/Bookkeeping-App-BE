using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository.Tests;

public class UserModelTests
{
    private readonly Microsoft.EntityFrameworkCore.Metadata.IEntityType _user = ModelTestHelper.Entity<User>();

    [Fact]
    public void User_GoogleId_and_Email_have_unique_indexes()
    {
        var uniqueIndexes = _user.GetIndexes()
            .Where(i => i.IsUnique)
            .Select(i => string.Join(",", i.Properties.Select(p => p.Name)))
            .ToList();

        Assert.Contains("GoogleId", uniqueIndexes);
        Assert.Contains("Email", uniqueIndexes);
    }

    [Fact]
    public void User_Role_is_stored_as_string_and_defaults_to_Customer()
    {
        var role = _user.FindProperty(nameof(User.Role))!;

        Assert.Equal(typeof(string), role.GetProviderClrType());
        Assert.Equal(UserRole.Customer, role.GetDefaultValue());
    }
}
