using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository.Tests;

public class RequestModelTests
{
    private readonly Microsoft.EntityFrameworkCore.Metadata.IEntityType _request = ModelTestHelper.Entity<Request>();

    [Fact]
    public void Request_has_two_foreign_keys_to_Users()
    {
        var userKeys = _request.GetForeignKeys()
            .Where(fk => fk.PrincipalEntityType.ClrType == typeof(User))
            .ToDictionary(fk => fk.Properties.Single().Name);

        Assert.Equal(2, userKeys.Count);
        Assert.True(userKeys[nameof(Request.UserId)].IsRequired);
        Assert.False(userKeys[nameof(Request.DecidedByUserId)].IsRequired);
    }

    [Fact]
    public void Request_Status_defaults_to_Pending_and_enums_are_strings()
    {
        var status = _request.FindProperty(nameof(Request.Status))!;

        Assert.Equal(RequestStatus.Pending, status.GetDefaultValue());
        Assert.Equal(typeof(string), status.GetProviderClrType());
        Assert.Equal(typeof(string), _request.FindProperty(nameof(Request.Type))!.GetProviderClrType());
    }

    [Fact]
    public void Request_RequestedAt_defaults_to_now()
    {
        Assert.Equal("now()", _request.FindProperty(nameof(Request.RequestedAt))!.GetDefaultValueSql());
    }

    [Fact]
    public void Request_PurchasePrice_is_nullable_numeric_10_2()
    {
        var price = _request.FindProperty(nameof(Request.PurchasePrice))!;

        Assert.True(price.IsNullable);
        Assert.Equal("numeric(10,2)", price.GetColumnType());
    }

    [Fact]
    public void All_foreign_keys_restrict_delete()
    {
        var foreignKeys = ModelTestHelper.BuildModel().GetEntityTypes().SelectMany(e => e.GetForeignKeys()).ToList();

        Assert.NotEmpty(foreignKeys);
        Assert.All(foreignKeys, fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
    }

    [Fact]
    public void Request_Quantity_defaults_to_1_and_must_be_positive()
    {
        Assert.Equal(1, _request.FindProperty(nameof(Request.Quantity))!.GetDefaultValue());
        var check = Assert.Single(_request.GetCheckConstraints());
        Assert.Equal("CK_Requests_Quantity_Positive", check.Name);
        Assert.Equal("\"Quantity\" >= 1", check.Sql);
    }
}
