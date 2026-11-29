using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

/// <summary>
/// M:N через ЯВНУ проміжну сутність: складений ключ (ProductId, CategoryId)
/// і власне поле AddedAt, якого автоматичний M:N не дозволив би зберегти.
/// </summary>
public sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("ProductCategories");

        builder.HasKey(pc => new { pc.ProductId, pc.CategoryId });   // складений ключ

        builder.Property(pc => pc.AddedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(pc => pc.AddedBy).IsRequired().HasMaxLength(100).HasDefaultValue("system");
        builder.Property(pc => pc.IsPrimary).HasDefaultValue(false);
        builder.Property(pc => pc.SortOrder).HasDefaultValue(0);

        builder.HasOne(pc => pc.Product)
               .WithMany(p => p.ProductCategories)
               .HasForeignKey(pc => pc.ProductId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(pc => pc.Category)
               .WithMany(c => c.ProductCategories)
               .HasForeignKey(pc => pc.CategoryId)
               .OnDelete(DeleteBehavior.Restrict);

        // Головний запит вітрини: товари категорії в заданому порядку.
        builder.HasIndex(pc => new { pc.CategoryId, pc.SortOrder }).HasDatabaseName("IX_PC_Category_Sort");

        // Одна основна категорія на товар.
        builder.HasIndex(pc => pc.ProductId)
               .IsUnique()
               .HasFilter("[IsPrimary] = 1")
               .HasDatabaseName("UX_PC_OnePrimary");
    }
}
