using System.Data;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>
/// Unit of Work: одне з'єднання на операцію, одна транзакція для всіх репозиторіїв,
/// гарантований Commit або Rollback. Аналог IUnitOfWork з Ordering.Domain/SeedWork в eShop,
/// але реалізований вручну на ADO.NET.
/// </summary>
public interface IUnitOfWork : IAsyncDisposable
{
    ICustomerRepository Customers { get; }
    IOrderRepository Orders { get; }
    ICatalogProductRepository CatalogProducts { get; }
    IPromotionRepository Promotions { get; }

    bool HasActiveTransaction { get; }

    /// <summary>
    /// Починає транзакцію. За замовчуванням ReadCommitted — компроміс між кількістю
    /// аномалій читання та ризиком взаємних блокувань (див. README).
    /// </summary>
    Task BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken ct = default);

    Task CommitAsync(CancellationToken ct = default);

    Task RollbackAsync(CancellationToken ct = default);
}
