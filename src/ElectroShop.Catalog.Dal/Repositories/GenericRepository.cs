using System.Linq.Expressions;
using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using ElectroShop.Catalog.Dal.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal.Repositories;

/// <summary>
/// Реалізація Async Generic Repository на DbSet&lt;T&gt;.
/// Репозиторій НЕ викликає SaveChangesAsync — це робить Unit of Work один раз
/// наприкінці бізнес-операції, тож усі зміни потрапляють у базу однією транзакцією.
/// </summary>
public class GenericRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly CatalogDbContext Context;
    protected readonly DbSet<T> Set;

    public GenericRepository(CatalogDbContext context)
    {
        Context = context;
        Set = context.Set<T>();
    }

    public virtual async Task<T?> GetByIdAsync(object id, CancellationToken ct = default)
        => await Set.FindAsync(new[] { id }, ct);

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
        => await Set.AsNoTracking().ToListAsync(ct);

    public virtual async Task<IReadOnlyList<T>> FindAsync(
        Expression<Func<T, bool>> predicate, CancellationToken ct = default)
        => await Set.AsNoTracking().Where(predicate).ToListAsync(ct);

    public virtual Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
        => Set.AnyAsync(predicate, ct);

    public virtual Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default)
        => predicate is null ? Set.CountAsync(ct) : Set.CountAsync(predicate, ct);

    public virtual async Task AddAsync(T entity, CancellationToken ct = default)
        => await Set.AddAsync(entity, ct);

    public virtual async Task AddRangeAsync(IEnumerable<T> entities, CancellationToken ct = default)
        => await Set.AddRangeAsync(entities, ct);

    // Update / Delete синхронні: змінюють лише стан у ChangeTracker.
    public virtual void Update(T entity) => Set.Update(entity);

    public virtual void Delete(T entity) => Set.Remove(entity);

    // --- Specification pattern: репозиторій лише застосовує специфікацію ---

    public virtual async Task<IReadOnlyList<T>> ListAsync(
        ISpecification<T> specification, CancellationToken ct = default)
        => await Set.WithSpecification(specification).ToListAsync(ct);

    public virtual Task<T?> FirstOrDefaultAsync(ISpecification<T> specification, CancellationToken ct = default)
        => Set.WithSpecification(specification).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Кількість за критеріями специфікації. Evaluator без пагінації —
    /// щоб totalCount рахувався по ВСІХ записах, а не по сторінці.
    /// </summary>
    public virtual Task<int> CountAsync(ISpecification<T> specification, CancellationToken ct = default)
        => SpecificationEvaluator.Default
            .GetQuery(Set.AsQueryable(), specification, evaluateCriteriaOnly: true)
            .CountAsync(ct);
}
