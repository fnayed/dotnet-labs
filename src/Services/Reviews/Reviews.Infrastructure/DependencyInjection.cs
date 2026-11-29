using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reviews.Application.Common.Interfaces;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Configuration;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.Queries;
using Reviews.Infrastructure.Repositories;
using Reviews.Infrastructure.Seeding;

namespace Reviews.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Реєструє інфраструктуру: налаштування MongoDB, контекст, реалізації
    /// доменних інтерфейсів і сервіси сідінгу та індексів.
    /// Мапінг BSON реєструється ОДИН раз, до першого звернення до бази.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MongoDbSettings>(configuration.GetSection(MongoDbSettings.SectionName));

        // Лаб. 05: якщо застосунок запущено під Aspire, рядок підключення приходить
        // у ConnectionStrings:ReviewsDb — він має пріоритет над appsettings.
        var aspireConnectionString = configuration.GetConnectionString("ReviewsDb");
        if (!string.IsNullOrWhiteSpace(aspireConnectionString))
        {
            services.PostConfigure<MongoDbSettings>(settings =>
            {
                settings.ConnectionString = aspireConnectionString;

                var mongoUrl = MongoDB.Driver.MongoUrl.Create(aspireConnectionString);
                if (!string.IsNullOrWhiteSpace(mongoUrl.DatabaseName))
                    settings.DatabaseName = mongoUrl.DatabaseName;
            });
        }

        BsonMappingRegistration.Register();

        // MongoClient усередині контексту сам керує пулом з'єднань → Singleton.
        services.AddSingleton<MongoDbContext>();

        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IDiscussionRepository, DiscussionRepository>();
        services.AddScoped<IReviewQueries, ReviewQueries>();

        services.AddScoped<IDataSeeder, ReviewSeeder>();
        services.AddScoped<IIndexCreationService, MongoIndexCreationService>();

        return services;
    }
}
