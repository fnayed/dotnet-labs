using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ElectroShop.Catalog.Dal;

/// <summary>
/// Потрібна лише інструменту dotnet-ef, коли команда виконується без
/// стартового проєкту. Рядок підключення можна перевизначити змінною
/// оточення CATALOG_DB_CONNECTION.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CATALOG_DB_CONNECTION")
            ?? "Server=localhost;Database=ElectroShop_Catalog;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(CatalogDbContext).Assembly.FullName))
            .Options;

        return new CatalogDbContext(options);
    }
}
