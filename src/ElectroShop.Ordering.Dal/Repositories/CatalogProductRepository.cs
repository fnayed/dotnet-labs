using Dapper;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Repositories;

/// <summary>
/// Другий Dapper-репозиторій зі спільною базою BaseDapperRepository&lt;T&gt;:
/// локальна копія довідника Каталогу (ord.CatalogProductsReplica).
/// </summary>
public sealed class CatalogProductRepository : BaseDapperRepository<CatalogProduct>, ICatalogProductRepository
{
    public CatalogProductRepository(IDbSession session, ILogger<CatalogProductRepository> logger)
        : base(session, logger, table: "ord.CatalogProductsReplica", idColumn: "Id")
    {
    }

    /// <summary>Вставка/оновлення копії — викликається обробником події ProductChanged.</summary>
    public override async Task<long> InsertAsync(CatalogProduct entity, CancellationToken ct = default)
    {
        const string sql = """
                           INSERT INTO ord.CatalogProductsReplica (Id, Sku, Name, BrandName, Price, StockQuantity, IsActive, SourceVersion)
                           VALUES (@Id, @Sku, @Name, @BrandName, @Price, @StockQuantity, @IsActive, @SourceVersion);
                           """;

        await ExecuteAsync(() => Connection.ExecuteAsync(Command(sql, new
        {
            entity.Id,
            entity.Sku,
            entity.Name,
            entity.BrandName,
            entity.Price,
            entity.StockQuantity,
            entity.IsActive,
            entity.SourceVersion
        }, ct)), ct);

        return entity.Id;   // Id приходить із сервісу-власника, не генерується тут
    }

    public override async Task<bool> UpdateAsync(CatalogProduct entity, CancellationToken ct = default)
    {
        // Оновлюємо лише якщо подія новіша за вже збережену версію (захист від застарілих повідомлень).
        const string sql = """
                           UPDATE ord.CatalogProductsReplica
                           SET    Sku = @Sku, Name = @Name, BrandName = @BrandName, Price = @Price,
                                  IsActive = @IsActive, SourceVersion = @SourceVersion, SyncedAt = SYSUTCDATETIME()
                           WHERE  Id = @Id AND SourceVersion <= @SourceVersion;
                           """;

        var affected = await ExecuteAsync(() => Connection.ExecuteAsync(Command(sql, new
        {
            entity.Id,
            entity.Sku,
            entity.Name,
            entity.BrandName,
            entity.Price,
            entity.IsActive,
            entity.SourceVersion
        }, ct)), ct);

        return affected > 0;
    }

    public async Task<IReadOnlyList<CatalogProduct>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToArray();
        if (list.Length == 0) return Array.Empty<CatalogProduct>();

        // Dapper розгортає масив у набір параметрів (@ids1, @ids2, …) — не конкатенація.
        const string sql = "SELECT * FROM ord.CatalogProductsReplica WHERE Id IN @ids;";

        var rows = await ExecuteAsync(() => Connection.QueryAsync<CatalogProduct>(
            Command(sql, new { ids = list }, ct)), ct);

        return rows.ToList();
    }

    /// <summary>
    /// Списання залишку в межах ПОТОЧНОЇ транзакції Unit of Work.
    /// Умова StockQuantity &gt;= @quantity робить операцію атомарною: якщо товару
    /// не вистачає, оновлено 0 рядків і метод повертає false (сервіс кине 409).
    /// </summary>
    public async Task<bool> TryRemoveStockAsync(long productId, int quantity, CancellationToken ct = default)
    {
        const string sql = """
                           UPDATE ord.CatalogProductsReplica
                           SET    StockQuantity = StockQuantity - @quantity,
                                  SyncedAt      = SYSUTCDATETIME()
                           WHERE  Id = @productId
                             AND  IsActive = 1
                             AND  StockQuantity >= @quantity;
                           """;

        var affected = await ExecuteAsync(() => Connection.ExecuteAsync(
            Command(sql, new { productId, quantity }, ct)), ct);

        return affected > 0;
    }
}
