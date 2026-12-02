using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class BookConfiguration : IEntityTypeConfiguration<Book>
{
    public void Configure(EntityTypeBuilder<Book> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_Books_Stock_NonNegative", "\"Stock\" >= 0"));

        builder.HasIndex(b => b.Isbn).IsUnique();

        builder.Property(b => b.Price).HasColumnType("numeric(10,2)");
        builder.Property(b => b.Version).IsRowVersion();
        builder.Property(b => b.CreatedAt).HasDefaultValueSql("now()");
    }
}
