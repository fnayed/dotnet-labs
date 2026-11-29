using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Reviews.Application.Common.Behaviors;

namespace Reviews.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Реєструє шар Application: MediatR з автоматичним скануванням обробників,
    /// pipeline behaviors і валідатори FluentValidation.
    ///
    /// ПОРЯДОК behaviors важливий — він визначає порядок виконання:
    ///   Logging (зовнішній) → Performance → Validation (біля обробника) → Handler.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));        // зовнішній
            cfg.AddOpenBehavior(typeof(PerformanceBehavior<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));     // біля обробника
        });

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped);

        return services;
    }
}
