using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class RequestConfiguration : IEntityTypeConfiguration<Request>
{
    public void Configure(EntityTypeBuilder<Request> builder)
    {
        builder.HasOne(r => r.User)
            .WithMany(u => u.Requests)
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.DecidedBy)
            .WithMany()
            .HasForeignKey(r => r.DecidedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.Book)
            .WithMany(b => b.Requests)
            .HasForeignKey(r => r.BookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(r => r.Status).HasDefaultValue(RequestStatus.Pending);
        builder.Property(r => r.RequestedAt).HasDefaultValueSql("now()");
        builder.Property(r => r.PurchasePrice).HasColumnType("numeric(10,2)");
        builder.Property(r => r.Version).IsRowVersion();
    }
}
