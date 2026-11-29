namespace ElectroShop.Ordering.Domain.Models;

/// <summary>
/// Локальна копія довідника Каталогу — таблиця ord.CatalogProductsReplica.
/// Цей сервіс НЕ є власником Name/Price: вони оновлюються подією ProductChanged.
/// Залишок (StockQuantity) резервується під час підтвердження замовлення.
/// </summary>
public class CatalogProduct
{
    public long Id { get; set; }                // той самий Id, що в БД Каталогу
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string? BrandName { get; set; }
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; }
    public long SourceVersion { get; set; }
    public DateTime SyncedAt { get; set; }
}
