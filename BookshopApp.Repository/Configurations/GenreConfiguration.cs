using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder)
    {
        builder.Property(g => g.Name).HasMaxLength(Genre.NameMaxLength).IsRequired();
        builder.Property(g => g.Slug).HasMaxLength(Genre.SlugMaxLength).IsRequired();
        builder.Property(g => g.Description).HasMaxLength(Genre.DescriptionMaxLength);

        builder.HasIndex(g => g.Slug).IsUnique();

        builder.Property(g => g.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(g => g.UpdatedAt).HasDefaultValueSql("now()");
    }
}
