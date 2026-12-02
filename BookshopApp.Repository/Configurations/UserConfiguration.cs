using BookshopApp.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookshopApp.Repository.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasIndex(u => u.GoogleId).IsUnique();
        builder.HasIndex(u => u.Email).IsUnique();

        builder.Property(u => u.Role).HasDefaultValue(UserRole.Customer);
        builder.Property(u => u.CreatedAt).HasDefaultValueSql("now()");
    }
}
