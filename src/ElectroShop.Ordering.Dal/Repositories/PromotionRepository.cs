using System.Data;
using Dapper;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Repositories;

/// <summary>Акції — третій репозиторій на Dapper зі спільною базою CRUD.</summary>
public sealed class PromotionRepository : BaseDapperRepository<Promotion>, IPromotionRepository
{
    public PromotionRepository(IDbSession session, ILogger<PromotionRepository> logger)
        : base(session, logger, table: "ord.Promotions", idColumn: "Id", aliveFilter: "IsDeleted = 0")
    {
    }

    public override Task<long> InsertAsync(Promotion entity, CancellationToken ct = default)
    {
        const string sql = """
                           INSERT INTO ord.Promotions (Code, Description, DiscountPct, ValidFrom, ValidTo)
                           OUTPUT INSERTED.Id
                           VALUES (@Code, @Description, @DiscountPct, @ValidFrom, @ValidTo);
                           """;

        return ExecuteAsync(() => Connection.ExecuteScalarAsync<long>(Command(sql, new
        {
            entity.Code,
            entity.Description,
            entity.DiscountPct,
            entity.ValidFrom,
            entity.ValidTo
        }, ct)), ct);
    }

    public override async Task<bool> UpdateAsync(Promotion entity, CancellationToken ct = default)
    {
        const string sql = """
                           UPDATE ord.Promotions
                           SET    Description = @Description, DiscountPct = @DiscountPct,
                                  ValidFrom = @ValidFrom, ValidTo = @ValidTo,
                                  UpdatedAt = SYSUTCDATETIME(), UpdatedBy = SUSER_SNAME()
                           WHERE  Id = @Id AND IsDeleted = 0;
                           """;

        var affected = await ExecuteAsync(() => Connection.ExecuteAsync(Command(sql, new
        {
            entity.Id,
            entity.Description,
            entity.DiscountPct,
            entity.ValidFrom,
            entity.ValidTo
        }, ct)), ct);

        return affected > 0;
    }

    public Task<Promotion?> GetActiveByCodeAsync(string code, DateTime onDate, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT TOP (1) *
                           FROM   ord.Promotions
                           WHERE  Code = @code
                             AND  IsDeleted = 0
                             AND  @onDate BETWEEN ValidFrom AND ValidTo;
                           """;

        return ExecuteAsync(() => Connection.QueryFirstOrDefaultAsync<Promotion>(
            Command(sql, new { code, onDate = onDate.Date }, ct)), ct);
    }

    /// <summary>Виклик процедури ord.usp_Order_ApplyPromotion (Лаб. 01) у поточній транзакції.</summary>
    public Task ApplyToOrderAsync(long orderId, string promotionCode, CancellationToken ct = default)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@OrderId", orderId, DbType.Int64);
        parameters.Add("@PromotionCode", promotionCode, DbType.String, size: 32);

        return ExecuteAsync(() => Connection.ExecuteAsync(
            Command("ord.usp_Order_ApplyPromotion", parameters, ct, CommandType.StoredProcedure)), ct);
    }
}
