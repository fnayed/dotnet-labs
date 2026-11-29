using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

public sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.ToTable("Brands");
        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name).IsRequired().HasMaxLength(100);
        builder.Property(b => b.Country).HasMaxLength(60);
        builder.Property(b => b.IsDeleted).HasDefaultValue(false);
        builder.Property(b => b.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(b => b.Name).IsUnique().HasDatabaseName("UX_Brands_Name");

        builder.Metadata.FindNavigation(nameof(Brand.Products))!
               .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.HasQueryFilter(b => !b.IsDeleted);

        // СТАТИЧНИЙ СІДІНГ довідника з фіксованими Id — частина міграції.
        builder.HasData(
            new { Id = 1, Name = "Lenta", Country = "Україна", IsDeleted = false, CreatedAt = new DateTime(2026, 1, 1) },
            new { Id = 2, Name = "Nordic", Country = "Польща", IsDeleted = false, CreatedAt = new DateTime(2026, 1, 1) },
            new { Id = 3, Name = "Kinex", Country = "Чехія", IsDeleted = false, CreatedAt = new DateTime(2026, 1, 1) });
    }
}
