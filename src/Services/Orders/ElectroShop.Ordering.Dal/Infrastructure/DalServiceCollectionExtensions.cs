using ElectroShop.Ordering.Dal.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Infrastructure;

public static class DalServiceCollectionExtensions
{
    /// <summary>Назва рядка підключення. Має збігатися з іменем ресурсу бази в Aspire AppHost.</summary>
    public const string ConnectionStringName = "OrderingDb";

    /// <summary>
    /// Реєструє шар доступу до даних. Unit of Work — Scoped: один екземпляр і
    /// ОДНЕ з'єднання на HTTP-запит; репозиторії роздає сам UoW, тож вони
    /// гарантовано бачать ту саму транзакцію.
    /// </summary>
    public static IServiceCollection AddDataAccessLayer(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Не задано рядок підключення '{ConnectionStringName}'. " +
                $"Додайте ConnectionStrings:{ConnectionStringName} в appsettings.json " +
                $"або змінну оточення ConnectionStrings__{ConnectionStringName}.");

        services.AddScoped<IUnitOfWork>(sp => new UnitOfWork(
            connectionString,
            sp.GetRequiredService<ILoggerFactory>()));

        // Репозиторії доступні і напряму — завжди з того самого Scoped UoW.
        services.AddScoped<ICustomerRepository>(sp => sp.GetRequiredService<IUnitOfWork>().Customers);
        services.AddScoped<IOrderRepository>(sp => sp.GetRequiredService<IUnitOfWork>().Orders);
        services.AddScoped<ICatalogProductRepository>(sp => sp.GetRequiredService<IUnitOfWork>().CatalogProducts);
        services.AddScoped<IPromotionRepository>(sp => sp.GetRequiredService<IUnitOfWork>().Promotions);

        return services;
    }
}
