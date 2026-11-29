using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Mapping;
using ElectroShop.Ordering.Bll.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ElectroShop.Ordering.Bll;

public static class BllServiceCollectionExtensions
{
    /// <summary>
    /// Реєструє бізнес-логіку: профілі AutoMapper (централізовано, зі збірки BLL)
    /// і сервіси (Scoped — живуть стільки ж, скільки Unit of Work).
    /// </summary>
    public static IServiceCollection AddBusinessLogicLayer(this IServiceCollection services)
    {
        services.AddAutoMapper(typeof(OrderingProfile).Assembly);

        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IOrderService, OrderService>();

        return services;
    }
}
