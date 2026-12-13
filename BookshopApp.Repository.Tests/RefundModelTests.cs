using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BookshopApp.Repository.Tests;

public class RefundModelTests
{
    private readonly IEntityType _refund = ModelTestHelper.Entity<Refund>();

    [Fact]
    public void Table_is_Refunds()
    {
        Assert.Equal("Refunds", _refund.GetTableName());
    }

    [Fact]
    public void Amount_is_nullable_numeric_10_2()
    {
        var amount = _refund.FindProperty(nameof(Refund.Amount))!;

        Assert.True(amount.IsNullable);
        Assert.Equal("numeric(10,2)", amount.GetColumnType());
    }

    [Fact]
    public void Reason_is_optional_and_at_most_500()
    {
        var reason = _refund.FindProperty(nameof(Refund.Reason))!;

        Assert.True(reason.IsNullable);
        Assert.Equal(500, reason.GetMaxLength());
    }

    [Fact]
    public void Status_is_stored_as_text_and_defaults_to_Pending()
    {
        var status = _refund.FindProperty(nameof(Refund.Status))!;

        Assert.Equal(typeof(string), status.GetProviderClrType());
        Assert.Equal(RequestStatus.Pending, status.GetDefaultValue());
    }

    [Fact]
    public void RequestedAt_defaults_to_now()
    {
        Assert.Equal("now()", _refund.FindProperty(nameof(Refund.RequestedAt))!.GetDefaultValueSql());
    }

    [Fact]
    public void Version_is_xmin_concurrency_token()
    {
        var version = _refund.FindProperty(nameof(Refund.Version))!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal("xmin", version.GetColumnName());
    }

    [Fact]
    public void Only_one_pending_or_approved_refund_per_purchase()
    {
        var index = _refund.GetIndexes().Single(i => i.Properties.Single().Name == nameof(Refund.PurchaseId));

        Assert.True(index.IsUnique);
        Assert.Equal("\"Status\" IN ('Pending', 'Approved')", index.GetFilter());
    }

    [Fact]
    public void Links_to_the_purchase_and_the_deciding_admin()
    {
        var keys = _refund.GetForeignKeys().ToDictionary(fk => fk.Properties.Single().Name);

        Assert.Equal(typeof(Request), keys[nameof(Refund.PurchaseId)].PrincipalEntityType.ClrType);
        Assert.True(keys[nameof(Refund.PurchaseId)].IsRequired);
        Assert.Equal(typeof(User), keys[nameof(Refund.DecidedByUserId)].PrincipalEntityType.ClrType);
        Assert.False(keys[nameof(Refund.DecidedByUserId)].IsRequired);
    }
}
