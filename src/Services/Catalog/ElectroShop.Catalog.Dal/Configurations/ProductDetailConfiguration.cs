using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

/// <summary>Зв'язок 1:1 — первинний ключ залежної сутності є водночас зовнішнім.</summary>
public sealed class ProductDetailConfiguration : IEntityTypeConfiguration<ProductDetail>
{
    public void Configure(EntityTypeBuilder<ProductDetail> builder)
    {
        builder.ToTable("ProductDetails", t =>
        {
            t.HasCheckConstraint("CK_ProductDetails_Weight", "[WeightGrams] IS NULL OR [WeightGrams] > 0");
            t.HasCheckConstraint("CK_ProductDetails_Specs", "[SpecsJson] IS NULL OR ISJSON([SpecsJson]) = 1");
        });

        builder.HasKey(d => d.ProductId);            // PK = FK → 1:1

        builder.Property(d => d.ProductId).ValueGeneratedNever();
        builder.Property(d => d.Description).HasMaxLength(4000);
        builder.Property(d => d.SpecsJson).HasMaxLength(4000);
        builder.Property(d => d.WarrantyMonths).HasDefaultValue((byte)12);
    }
}
