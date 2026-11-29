using System.Data;
using System.Data.Common;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Dal.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Infrastructure;

/// <summary>
/// Unit of Work на ADO.NET: відкриває ОДНЕ з'єднання на HTTP-запит (реєструється Scoped),
/// починає транзакцію з потрібним рівнем ізоляції й роздає всім репозиторіям
/// те саме з'єднання та ПОТОЧНУ транзакцію через <see cref="IDbSession"/>.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork, IDbSession
{
    private readonly SqlConnection _connection;
    private readonly ILogger<UnitOfWork> _logger;
    private readonly ILoggerFactory _loggerFactory;

    private SqlTransaction? _transaction;
    private bool _disposed;

    private ICustomerRepository? _customers;
    private IOrderRepository? _orders;
    private ICatalogProductRepository? _catalogProducts;
    private IPromotionRepository? _promotions;

    public UnitOfWork(string connectionString, ILoggerFactory loggerFactory)
    {
        _connection = new SqlConnection(connectionString);
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<UnitOfWork>();
    }

    // --- IDbSession: саме це бачать репозиторії ---------------------------
    public DbConnection Connection => _connection;
    public DbTransaction? Transaction => _transaction;

    public async Task EnsureOpenAsync(CancellationToken ct = default)
    {
        if (_connection.State == ConnectionState.Closed)
            await _connection.OpenAsync(ct).ConfigureAwait(false);
    }

    // --- репозиторії (ліниво, усі на одній сесії) -------------------------
    public ICustomerRepository Customers =>
        _customers ??= new CustomerRepository(this, _loggerFactory.CreateLogger<CustomerRepository>());

    public IOrderRepository Orders =>
        _orders ??= new OrderRepository(this, _loggerFactory.CreateLogger<OrderRepository>());

    public ICatalogProductRepository CatalogProducts =>
        _catalogProducts ??= new CatalogProductRepository(this, _loggerFactory.CreateLogger<CatalogProductRepository>());

    public IPromotionRepository Promotions =>
        _promotions ??= new PromotionRepository(this, _loggerFactory.CreateLogger<PromotionRepository>());

    // --- транзакції -------------------------------------------------------
    public bool HasActiveTransaction => _transaction is not null;

    public async Task BeginTransactionAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken ct = default)
    {
        if (_transaction is not null)
            throw new InvalidOperationException("Транзакцію вже розпочато для цього Unit of Work.");

        await EnsureOpenAsync(ct).ConfigureAwait(false);
        _transaction = (SqlTransaction)await _connection
            .BeginTransactionAsync(isolationLevel, ct)
            .ConfigureAwait(false);

        _logger.LogDebug("Транзакцію розпочато (рівень ізоляції {IsolationLevel})", isolationLevel);
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (_transaction is null)
            throw new InvalidOperationException("Немає активної транзакції для підтвердження.");

        try
        {
            await _transaction.CommitAsync(ct).ConfigureAwait(false);
            _logger.LogDebug("Транзакцію підтверджено");
        }
        finally
        {
            await DisposeTransactionAsync().ConfigureAwait(false);
        }
    }

    public async Task RollbackAsync(CancellationToken ct = default)
    {
        if (_transaction is null) return;

        try
        {
            await _transaction.RollbackAsync(ct).ConfigureAwait(false);
            _logger.LogWarning("Транзакцію відкочено");
        }
        catch (Exception ex)
        {
            // Транзакція могла вже бути «приречена» (doomed) помилкою процедури з XACT_ABORT ON.
            _logger.LogWarning(ex, "Відкат транзакції завершився помилкою — транзакція вже була закрита сервером");
        }
        finally
        {
            await DisposeTransactionAsync().ConfigureAwait(false);
        }
    }

    private async Task DisposeTransactionAsync()
    {
        if (_transaction is null) return;
        await _transaction.DisposeAsync().ConfigureAwait(false);
        _transaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        // Незавершена транзакція на момент знищення Scope — завжди відкат.
        if (_transaction is not null)
        {
            _logger.LogWarning("Unit of Work знищується з незавершеною транзакцією — виконується відкат");
            await RollbackAsync().ConfigureAwait(false);
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
    }
}
