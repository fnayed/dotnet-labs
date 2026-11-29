using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Mapping;
using ElectroShop.Catalog.Bll.Services;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ElectroShop.Catalog.Bll;

public static class BllServiceCollectionExtensions
{
    /// <summary>
    /// Реєструє бізнес-логіку: профілі AutoMapper, валідатори FluentValidation
    /// (AddValidatorsFromAssembly — викликаються ЯВНО в контролерах) і сервіси.
    /// </summary>
    public static IServiceCollection AddCatalogBusinessLogic(this IServiceCollection services)
    {
        services.AddAutoMapper(typeof(CatalogProfile).Assembly);
        services.AddValidatorsFromAssemblyContaining<CatalogProfile>(ServiceLifetime.Scoped);

        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICategoryService, CategoryService>();

        return services;
    }
}
