using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ElectroShop.Catalog.Dal.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories", t =>
            t.HasCheckConstraint("CK_Categories_NotSelfParent", "[ParentCategoryId] IS NULL OR [ParentCategoryId] <> [Id]"));

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).IsRequired().HasMaxLength(120);
        builder.Property(c => c.Slug).IsRequired().HasMaxLength(140);
        builder.Property(c => c.IsDeleted).HasDefaultValue(false);
        builder.Property(c => c.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(c => c.Slug).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UX_Categories_Slug_Alive");
        builder.HasIndex(c => c.ParentCategoryId).HasDatabaseName("IX_Categories_Parent");

        // 1:N сама на себе (ієрархія); без каскаду — циклічні каскади заборонені.
        builder.HasOne(c => c.Parent)
               .WithMany(c => c.Children)
               .HasForeignKey(c => c.ParentCategoryId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.Metadata.FindNavigation(nameof(Category.Children))!
               .SetPropertyAccessMode(PropertyAccessMode.Field);
        builder.Metadata.FindNavigation(nameof(Category.ProductCategories))!
               .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.HasQueryFilter(c => !c.IsDeleted);

        // Статичний сідінг довідника категорій (фіксовані Id).
        var created = new DateTime(2026, 1, 1);
        builder.HasData(
            new { Id = 1, Name = "Комп'ютерна техніка", Slug = "computers", IsDeleted = false, CreatedAt = created },
            new { Id = 2, Name = "Аудіо", Slug = "audio", IsDeleted = false, CreatedAt = created },
            new { Id = 3, Name = "Аксесуари", Slug = "accessories", IsDeleted = false, CreatedAt = created },
            new { Id = 4, Name = "Ноутбуки", Slug = "laptops", ParentCategoryId = 1, IsDeleted = false, CreatedAt = created },
            new { Id = 5, Name = "Монітори", Slug = "monitors", ParentCategoryId = 1, IsDeleted = false, CreatedAt = created },
            new { Id = 6, Name = "Смартфони", Slug = "phones", ParentCategoryId = 1, IsDeleted = false, CreatedAt = created },
            new { Id = 7, Name = "Навушники", Slug = "headphones", ParentCategoryId = 2, IsDeleted = false, CreatedAt = created },
            new { Id = 8, Name = "Клавіатури", Slug = "keyboards", ParentCategoryId = 3, IsDeleted = false, CreatedAt = created },
            new { Id = 9, Name = "Накопичувачі", Slug = "storage", ParentCategoryId = 3, IsDeleted = false, CreatedAt = created });
    }
}
