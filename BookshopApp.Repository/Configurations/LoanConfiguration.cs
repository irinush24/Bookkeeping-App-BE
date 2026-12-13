using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public void Configure(EntityTypeBuilder<Loan> builder)
    {
        builder.HasOne(l => l.Request)
            .WithOne(r => r.Loan)
            .HasForeignKey<Loan>(l => l.RequestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(l => l.Version).IsRowVersion();
    }
}
