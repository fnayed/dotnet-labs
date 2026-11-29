using System.Data;
using Dapper;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Repositories;

/// <summary>
/// Замовлення — ADO.NET + Dapper. Успадковує спільний CRUD з BaseDapperRepository&lt;T&gt;
/// і додає лише специфічні запити: multi-mapping, виклик збережуваної процедури,
/// перерахунок суми. Усі методи асинхронні (QueryAsync / ExecuteAsync).
/// </summary>
public sealed class OrderRepository : BaseDapperRepository<Order>, IOrderRepository
{
    public OrderRepository(IDbSession session, ILogger<OrderRepository> logger)
        : base(session, logger, table: "ord.Orders", idColumn: "Id", aliveFilter: "IsDeleted = 0")
    {
    }

    public override Task<long> InsertAsync(Order entity, CancellationToken ct = default)
    {
        const string sql = """
                           INSERT INTO ord.Orders (OrderNumber, CustomerId, StatusId, ShippingAddress, TotalAmount)
                           OUTPUT INSERTED.Id
                           VALUES (@OrderNumber, @CustomerId, @StatusId, @ShippingAddress, @TotalAmount);
                           """;

        return ExecuteAsync(() => Connection.ExecuteScalarAsync<long>(Command(sql, new
        {
            entity.OrderNumber,
            entity.CustomerId,
            StatusId = (byte)entity.StatusId,
            entity.ShippingAddress,
            entity.TotalAmount
        }, ct)), ct);
    }

    public override async Task<bool> UpdateAsync(Order entity, CancellationToken ct = default)
    {
        const string sql = """
                           UPDATE ord.Orders
                           SET    ShippingAddress = @ShippingAddress,
                                  UpdatedAt       = SYSUTCDATETIME(),
                                  UpdatedBy       = SUSER_SNAME()
                           WHERE  Id = @Id AND IsDeleted = 0;
                           """;

        var affected = await ExecuteAsync(() => Connection.ExecuteAsync(
            Command(sql, new { entity.Id, entity.ShippingAddress }, ct)), ct);

        return affected > 0;
    }

    /// <summary>
    /// Замовлення з позиціями ОДНИМ запитом — Dapper multi-mapping.
    /// Кожен рядок JOIN'у — Order + одна позиція; splitOn каже, з якого стовпця
    /// починається OrderItem.
    /// </summary>
    public async Task<Order?> GetWithItemsAsync(long id, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT  o.Id, o.OrderNumber, o.CustomerId, o.StatusId, o.OrderDate, o.PaidAt,
                                   o.ShippedAt, o.ShippingAddress, o.TotalAmount, o.DiscountAmount,
                                   o.CreatedAt, o.UpdatedAt, o.IsDeleted, o.RowVer,
                                   i.Id, i.OrderId, i.ProductId, i.ProductName,
                                   i.UnitPrice, i.Quantity, i.LineTotal
                           FROM    ord.Orders o
                           LEFT    JOIN ord.OrderItems i ON i.OrderId = o.Id
                           WHERE   o.Id = @id AND o.IsDeleted = 0
                           ORDER   BY i.Id;
                           """;

        Order? result = null;

        await ExecuteAsync(() => Connection.QueryAsync<Order, OrderItem, Order>(
            Command(sql, new { id }, ct),
            (order, item) =>                      // кожен рядок JOIN: Order + одна позиція
            {
                result ??= order;
                if (item is not null && item.Id != 0)
                    result.Items.Add(item);
                return order;
            },
            splitOn: "Id"), ct);                  // з другого стовпця Id починається OrderItem

        return result;
    }

    public async Task<IReadOnlyList<Order>> GetByCustomerAsync(
        long customerId, string? status, int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize is < 1 or > 200) pageSize = 20;

        // Фільтр за статусом — теж ПАРАМЕТР, жодної конкатенації з вхідними даними.
        const string sql = """
                           SELECT  o.Id, o.OrderNumber, o.CustomerId, o.StatusId, o.OrderDate, o.PaidAt,
                                   o.ShippedAt, o.ShippingAddress, o.TotalAmount, o.DiscountAmount,
                                   o.CreatedAt, o.UpdatedAt, o.IsDeleted, o.RowVer
                           FROM    ord.Orders o
                           JOIN    ord.OrderStatuses s ON s.Id = o.StatusId
                           WHERE   o.CustomerId = @customerId
                             AND   o.IsDeleted = 0
                             AND   (@status IS NULL OR s.Code = @status)
                           ORDER   BY o.OrderDate DESC
                           OFFSET  @skip ROWS FETCH NEXT @take ROWS ONLY;
                           """;

        var rows = await ExecuteAsync(() => Connection.QueryAsync<Order>(Command(sql, new
        {
            customerId,
            status,
            skip = (page - 1) * pageSize,
            take = pageSize
        }, ct)), ct);

        return rows.ToList();
    }

    public Task<long> AddItemAsync(OrderItem item, CancellationToken ct = default)
    {
        // ProductName і UnitPrice приходять знімком із BLL (політика дублювання, Лаб. 01).
        const string sql = """
                           INSERT INTO ord.OrderItems (OrderId, ProductId, ProductName, UnitPrice, Quantity)
                           OUTPUT INSERTED.Id
                           VALUES (@OrderId, @ProductId, @ProductName, @UnitPrice, @Quantity);
                           """;

        return ExecuteAsync(() => Connection.ExecuteScalarAsync<long>(Command(sql, new
        {
            item.OrderId,
            item.ProductId,
            item.ProductName,
            item.UnitPrice,
            item.Quantity
        }, ct)), ct);
    }

    public Task RecalculateTotalAsync(long orderId, CancellationToken ct = default)
    {
        const string sql = """
                           UPDATE o
                           SET    o.TotalAmount = ISNULL(x.Total, 0),
                                  o.UpdatedAt   = SYSUTCDATETIME()
                           FROM   ord.Orders o
                           CROSS  APPLY (SELECT SUM(LineTotal) AS Total FROM ord.OrderItems WHERE OrderId = @orderId) x
                           WHERE  o.Id = @orderId;
                           """;

        return ExecuteAsync(() => Connection.ExecuteAsync(Command(sql, new { orderId }, ct)), ct);
    }

    /// <summary>
    /// Виклик збережуваної процедури з Лаб. 01. Допустимість переходу перевіряє сама
    /// процедура; недопустимий перехід повертається помилкою 51033, яку
    /// SqlExceptionTranslator перетворює на BusinessConflictException → HTTP 409.
    /// </summary>
    public Task ChangeStatusAsync(long orderId, string newStatusCode, string? reason, CancellationToken ct = default)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@OrderId", orderId, DbType.Int64);
        parameters.Add("@NewStatus", newStatusCode, DbType.String, size: 30);
        parameters.Add("@Reason", reason, DbType.String, size: 400);

        return ExecuteAsync(() => Connection.ExecuteAsync(
            Command("ord.usp_Order_ChangeStatus", parameters, ct, CommandType.StoredProcedure)), ct);
    }

    public Task<string?> GetStatusCodeAsync(long orderId, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT s.Code
                           FROM   ord.Orders o
                           JOIN   ord.OrderStatuses s ON s.Id = o.StatusId
                           WHERE  o.Id = @orderId AND o.IsDeleted = 0;
                           """;

        return ExecuteAsync(() => Connection.ExecuteScalarAsync<string?>(Command(sql, new { orderId }, ct)), ct);
    }

    public async Task<IReadOnlyList<OrderStatusHistoryEntry>> GetStatusHistoryAsync(
        long orderId, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT  h.Id, h.OrderId, f.Code AS FromStatus, t.Code AS ToStatus,
                                   h.ChangedAt, h.ChangedBy, h.Reason
                           FROM    ord.OrderStatusHistory h
                           LEFT    JOIN ord.OrderStatuses f ON f.Id = h.FromStatusId
                           JOIN    ord.OrderStatuses t      ON t.Id = h.ToStatusId
                           WHERE   h.OrderId = @orderId
                           ORDER   BY h.ChangedAt;
                           """;

        var rows = await ExecuteAsync(() => Connection.QueryAsync<OrderStatusHistoryEntry>(
            Command(sql, new { orderId }, ct)), ct);

        return rows.ToList();
    }
}
