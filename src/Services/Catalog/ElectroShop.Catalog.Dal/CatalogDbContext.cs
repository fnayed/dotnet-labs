using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal;

/// <summary>
/// Контекст каталогу (Code First). Усі конфігурації сутностей підключені
/// ЦЕНТРАЛІЗОВАНО через ApplyConfigurationsFromAssembly — класи сутностей
/// лишаються чистими від деталей мапінгу.
/// </summary>
public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options) { }

    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductDetail> ProductDetails => Set<ProductDetail>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("cat");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
