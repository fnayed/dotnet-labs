using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Catalog.Dal.Seeding;

/// <summary>
/// ПРОГРАМНИЙ сідінг — виконується після MigrateAsync().
/// Ідемпотентний: перед кожною вставкою перевіряє наявність запису, тож
/// повторний запуск застосунку (чи кроку CI/CD) не створює дублікатів.
/// Довідники (Brands, Categories) наповнює статичний сідінг HasData у
/// конфігураціях — тут лише залежні дані.
/// </summary>
public static class CatalogDbInitializer
{
    public static async Task MigrateAndSeedAsync(
        CatalogDbContext context,
        ILogger logger,
        bool seedDemoData,
        CancellationToken ct = default)
    {
        await context.Database.MigrateAsync(ct);
        logger.LogInformation("Міграції застосовано");

        if (!seedDemoData)
        {
            logger.LogInformation("Сідінг демонстраційних даних вимкнено конфігурацією");
            return;
        }

        if (await context.Products.AnyAsync(ct))     // уже наповнено
        {
            logger.LogInformation("Сідінг пропущено: товари вже є в базі");
            return;
        }

        // Цілісність FK: довідники вже вставлені міграцією (HasData), далі — залежні записи.
        var brands = await context.Brands.ToDictionaryAsync(b => b.Name, ct);
        var categories = await context.Categories.ToDictionaryAsync(c => c.Slug, ct);

        var seed = new (string Sku, string Name, decimal Price, int Stock, string Brand, string Category, string Image)[]
        {
            ("NB-X15-16-512", "Ноутбук X15 16/512",      42999.00m, 12, "Lenta",  "laptops",    "https://cdn.electroshop.ua/p/1/main.webp"),
            ("PH-A54-8-256",  "Смартфон A54 8/256",      18499.00m, 30, "Nordic", "phones",     "https://cdn.electroshop.ua/p/2/main.webp"),
            ("HD-Q35-BT",     "Навушники Q35 Bluetooth",  4299.00m, 55, "Nordic", "headphones", "https://cdn.electroshop.ua/p/3/main.webp"),
            ("MN-27-QHD",     "Монітор 27\" QHD 165 Hz", 11250.00m,  8, "Lenta",  "monitors",   "https://cdn.electroshop.ua/p/4/main.webp"),
            ("KB-MECH-RGB",   "Клавіатура механічна RGB", 2399.00m, 40, "Kinex",  "keyboards",  "https://cdn.electroshop.ua/p/5/main.webp"),
            ("SSD-1TB-NVME",  "SSD 1 ТБ NVMe",            3150.00m,  5, "Kinex",  "storage",    "https://cdn.electroshop.ua/p/6/main.webp")
        };

        foreach (var row in seed)
        {
            if (await context.Products.AnyAsync(p => p.Sku == row.Sku, ct))
                continue;                                  // перевірка перед вставкою

            var product = new Product(row.Sku, row.Name, row.Price, brands[row.Brand].Id, row.Stock);
            product.SetDetail(new ProductDetail(
                description: $"{row.Name} — демонстраційний опис.",
                weightGrams: 500,
                warrantyMonths: 24,
                specsJson: "{\"warranty\":\"24m\"}"));
            product.AddImage(row.Image, row.Name, isPrimary: true);
            product.AssignCategory(categories[row.Category].Id, isPrimary: true, addedBy: "seed");

            await context.Products.AddAsync(product, ct);
        }

        var inserted = await context.SaveChangesAsync(ct);
        logger.LogInformation("Сідінг завершено, додано записів: {Count}", inserted);
    }
}
