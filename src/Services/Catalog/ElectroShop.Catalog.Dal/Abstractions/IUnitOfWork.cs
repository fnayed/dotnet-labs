using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Dal.Abstractions;

/// <summary>
/// Unit of Work: об'єднує репозиторії й зберігає ВСІ зміни одним
/// SaveChangesAsync() наприкінці бізнес-операції (EF Core загортає його
/// у власну транзакцію). У eShop цю роль виконує сам DbContext.
/// </summary>
public interface IUnitOfWork : IAsyncDisposable
{
    IProductRepository Products { get; }
    ICategoryRepository Categories { get; }
    IProductCategoryRepository ProductCategories { get; }
    IGenericRepository<Brand> Brands { get; }

    /// <summary>Єдина точка запису в базу.</summary>
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Явна транзакція — для сценаріїв із кількома SaveChangesAsync.</summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default);
}
