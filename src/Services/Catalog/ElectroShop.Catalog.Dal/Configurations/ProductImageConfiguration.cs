using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

public sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.ToTable("ProductImages");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.Url).IsRequired().HasMaxLength(400);
        builder.Property(i => i.Alt).HasMaxLength(200);
        builder.Property(i => i.SortOrder).HasDefaultValue(0);
        builder.Property(i => i.IsPrimary).HasDefaultValue(false);
        builder.Property(i => i.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(i => new { i.ProductId, i.Url }).IsUnique().HasDatabaseName("UX_ProductImages_Url");

        // Запит «усі зображення товару в порядку показу».
        builder.HasIndex(i => new { i.ProductId, i.SortOrder })
               .IncludeProperties(i => new { i.Url, i.Alt })
               .HasDatabaseName("IX_ProductImages_Product_Sort");

        // Лише одне головне зображення на товар.
        builder.HasIndex(i => i.ProductId)
               .IsUnique()
               .HasFilter("[IsPrimary] = 1")
               .HasDatabaseName("UX_ProductImages_OnePrimary");
    }
}
