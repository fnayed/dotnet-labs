using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Dal.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ElectroShop.Catalog.Dal;

public static class DalServiceCollectionExtensions
{
    public const string ConnectionStringName = "CatalogDb";

    /// <summary>
    /// Реєструє DbContext і шар доступу до даних.
    /// DbContext і Unit of Work — Scoped: один контекст на HTTP-запит.
    /// </summary>
    public static IServiceCollection AddCatalogDataAccess(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Не задано рядок підключення '{ConnectionStringName}'. " +
                $"Додайте ConnectionStrings:{ConnectionStringName} в appsettings.json " +
                $"або змінну оточення ConnectionStrings__{ConnectionStringName}.");

        services.AddDbContext<CatalogDbContext>(options =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(CatalogDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            });

            // Логування SQL-команд EF Core налаштовується Serilog'ом в Api;
            // тут лише дозволяємо бачити значення параметрів у Development.
            if (configuration.GetValue("EfCore:EnableSensitiveDataLogging", false))
                options.EnableSensitiveDataLogging();
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Репозиторії доступні і напряму — завжди з того самого Scoped контексту.
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductCategoryRepository, ProductCategoryRepository>();
        services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));

        return services;
    }
}
