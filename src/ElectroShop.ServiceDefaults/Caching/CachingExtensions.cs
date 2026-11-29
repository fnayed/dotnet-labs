using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ElectroShop.ServiceDefaults.Caching;

public static class CachingExtensions
{
    /// <summary>
    /// Реєструє кеш платформи:
    ///   L1 — IMemoryCache з обмеженням розміру та політиками витіснення;
    ///   L2 — IDistributedCache (Redis) реєструє сам сервіс через
    ///        builder.AddRedisDistributedCache("redis");
    ///   ITwoLevelCache — cache-aside поверх обох рівнів;
    ///   CacheMetrics — лічильники попадань/промахів для Dashboard.
    /// </summary>
    public static TBuilder AddPlatformCaching<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddMemoryCache(options =>
        {
            // Розмір у «одиницях» Size записів (кожен запис має Size = 1),
            // щоб кеш не з'їв усю пам'ять процесу.
            options.SizeLimit = builder.Configuration.GetValue("Cache:MemorySizeLimit", 10_000);

            // Частка записів, які витісняються під час перевищення ліміту.
            options.CompactionPercentage = 0.25;

            // Як часто перевіряти прострочені записи.
            options.ExpirationScanFrequency = TimeSpan.FromSeconds(30);
        });

        builder.Services.AddSingleton<CacheMetrics>();
        builder.Services.AddScoped<ITwoLevelCache, TwoLevelCache>();

        return builder;
    }
}
