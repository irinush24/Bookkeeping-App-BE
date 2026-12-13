using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository.Tests;

public class LoanModelTests
{
    private readonly Microsoft.EntityFrameworkCore.Metadata.IEntityType _loan = ModelTestHelper.Entity<Loan>();

    [Fact]
    public void Loan_RequestId_is_unique()
    {
        var fk = Assert.Single(_loan.GetForeignKeys());

        Assert.Equal(typeof(Request), fk.PrincipalEntityType.ClrType);
        Assert.True(fk.IsRequired);
        Assert.Contains(_loan.GetIndexes(),
            i => i.IsUnique && i.Properties.Single().Name == nameof(Loan.RequestId));
    }

    [Fact]
    public void Loan_default_period_is_14_days()
    {
        Assert.Equal(14, Loan.DefaultLoanDays);
    }

    [Fact]
    public void Loan_Version_is_xmin_concurrency_token()
    {
        var version = _loan.FindProperty(nameof(Loan.Version))!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal("xmin", version.GetColumnName());
    }

    [Fact]
    public void Loan_rules_are_14_day_extension_and_3_active_loans()
    {
        Assert.Equal(14, Loan.ExtensionDays);
        Assert.Equal(3, Loan.MaxActiveLoans);
    }
}
