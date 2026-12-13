using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.HasOne(r => r.Purchase)
            .WithMany(p => p.Refunds)
            .HasForeignKey(r => r.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.DecidedBy)
            .WithMany()
            .HasForeignKey(r => r.DecidedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // A purchase can have many rejected/cancelled refunds, but only one that is waiting or done
        builder.HasIndex(r => r.PurchaseId)
            .IsUnique()
            .HasFilter("\"Status\" IN ('Pending', 'Approved')");

        builder.Property(r => r.Status).HasDefaultValue(RequestStatus.Pending);
        builder.Property(r => r.Reason).HasMaxLength(Refund.ReasonMaxLength);
        builder.Property(r => r.RequestedAt).HasDefaultValueSql("now()");
        builder.Property(r => r.Amount).HasColumnType("numeric(10,2)");
        builder.Property(r => r.Version).IsRowVersion();
    }
}
