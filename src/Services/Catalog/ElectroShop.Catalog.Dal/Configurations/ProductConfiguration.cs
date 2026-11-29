using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

/// <summary>Таблиця cat.Products: ключі, довжини, decimal(18,2), індекси, CHECK, зв'язки.</summary>
public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products", t =>
        {
            t.HasCheckConstraint("CK_Products_Price", "[Price] > 0");
            t.HasCheckConstraint("CK_Products_Stock", "[StockQuantity] >= 0");
            t.HasCheckConstraint("CK_Products_Rating",
                "[AverageRating] IS NULL OR ([AverageRating] >= 1 AND [AverageRating] <= 5)");
        });

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Sku).IsRequired().HasMaxLength(64);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Price).HasPrecision(18, 2);
        builder.Property(p => p.AverageRating).HasPrecision(3, 2);
        builder.Property(p => p.StockQuantity).HasDefaultValue(0);
        builder.Property(p => p.IsActive).HasDefaultValue(true);
        builder.Property(p => p.IsDeleted).HasDefaultValue(false);
        builder.Property(p => p.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // Оптимістична конкурентність (rowversion з Лаб. 01).
        builder.Property(p => p.RowVer).IsRowVersion();

        // Унікальний артикул серед «живих» товарів.
        builder.HasIndex(p => p.Sku)
               .IsUnique()
               .HasFilter("[IsDeleted] = 0")
               .HasDatabaseName("UX_Products_Sku_Alive");

        // Індекс під запит вітрини: товари бренду за ціною.
        builder.HasIndex(p => new { p.BrandId, p.Price })
               .IncludeProperties(p => new { p.Name, p.Sku, p.StockQuantity })
               .HasFilter("[IsDeleted] = 0 AND [IsActive] = 1")
               .HasDatabaseName("IX_Products_Brand_Price");

        // Індекс під пошук за назвою.
        builder.HasIndex(p => p.Name).HasDatabaseName("IX_Products_Name");

        // 1:N — Brand → Products (довідник не каскадуємо).
        builder.HasOne(p => p.Brand)
               .WithMany(b => b.Products)
               .HasForeignKey(p => p.BrandId)
               .OnDelete(DeleteBehavior.Restrict);

        // 1:1 — Product ↔ ProductDetail (частина агрегату, каскад).
        builder.HasOne(p => p.Detail)
               .WithOne(d => d.Product)
               .HasForeignKey<ProductDetail>(d => d.ProductId)
               .OnDelete(DeleteBehavior.Cascade);

        // 1:N — Product → ProductImages.
        builder.HasMany(p => p.Images)
               .WithOne(i => i.Product)
               .HasForeignKey(i => i.ProductId)
               .OnDelete(DeleteBehavior.Cascade);

        // Колекції закриті для запису — EF звертається до backing field.
        builder.Metadata.FindNavigation(nameof(Product.Images))!
               .SetPropertyAccessMode(PropertyAccessMode.Field);
        builder.Metadata.FindNavigation(nameof(Product.ProductCategories))!
               .SetPropertyAccessMode(PropertyAccessMode.Field);

        // М'яке видалення: глобальний фільтр.
        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
