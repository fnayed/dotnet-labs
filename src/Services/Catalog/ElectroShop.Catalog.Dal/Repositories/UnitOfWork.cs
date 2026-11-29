using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Entities;
using ElectroShop.Catalog.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal.Repositories;

/// <summary>
/// Unit of Work над CatalogDbContext. Репозиторії лише змінюють стан сутностей
/// у ChangeTracker; запис у базу відбувається ОДИН раз — у SaveChangesAsync.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly CatalogDbContext _context;

    private IProductRepository? _products;
    private ICategoryRepository? _categories;
    private IProductCategoryRepository? _productCategories;
    private IGenericRepository<Brand>? _brands;

    public UnitOfWork(CatalogDbContext context) => _context = context;

    public IProductRepository Products => _products ??= new ProductRepository(_context);
    public ICategoryRepository Categories => _categories ??= new CategoryRepository(_context);
    public IProductCategoryRepository ProductCategories => _productCategories ??= new ProductCategoryRepository(_context);
    public IGenericRepository<Brand> Brands => _brands ??= new GenericRepository<Brand>(_context);

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException(
                "Запис змінено іншим користувачем — перезавантажте дані й повторіть спробу.", ex);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new ConflictException("Запис із такими унікальними значеннями вже існує.", ex);
        }
    }

    /// <summary>
    /// Явна транзакція для операцій, що потребують кількох SaveChangesAsync.
    /// Стратегія виконання враховує можливі повтори (retry on failure).
    /// </summary>
    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(ct);
            try
            {
                await operation(ct);
                await SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(ct);
                throw;
            }
        });
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
        || ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true;

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();
}
