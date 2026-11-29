using System.Data;
using Dapper;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Dal.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Repositories;

/// <summary>
/// Спільна база Dapper-репозиторіїв: універсальний CRUD написано ОДИН раз,
/// конкретні репозиторії додають лише специфічні запити (JOIN, агрегації, процедури).
///
/// Назва таблиці та стовпця ключа приходять із коду нащадка (константи), а не від
/// користувача, тому їх підстановка в текст запиту безпечна; усі ЗНАЧЕННЯ
/// передаються виключно параметрами.
/// </summary>
public abstract class BaseDapperRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly IDbSession Session;
    protected readonly ILogger Logger;

    private readonly string _table;
    private readonly string _idColumn;
    private readonly string? _aliveFilter;

    protected BaseDapperRepository(
        IDbSession session,
        ILogger logger,
        string table,
        string idColumn = "Id",
        string? aliveFilter = null)
    {
        Session = session;
        Logger = logger;
        _table = table;
        _idColumn = idColumn;
        _aliveFilter = aliveFilter;      // напр. "IsDeleted = 0"
    }

    protected IDbConnection Connection => Session.Connection;
    protected IDbTransaction? Transaction => Session.Transaction;   // ПОТОЧНА транзакція Unit of Work

    /// <summary>Створює команду Dapper з поточним з'єднанням, транзакцією і токеном скасування.</summary>
    protected CommandDefinition Command(
        string sql,
        object? parameters,
        CancellationToken ct,
        CommandType commandType = CommandType.Text) =>
        new(sql, parameters, Transaction, commandType: commandType, cancellationToken: ct);

    /// <summary>Єдина точка виконання: відкриває з'єднання й перекладає SqlException на доменні винятки.</summary>
    protected async Task<TResult> ExecuteAsync<TResult>(Func<Task<TResult>> action, CancellationToken ct)
    {
        await Session.EnsureOpenAsync(ct).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (SqlException ex) when (SqlExceptionTranslator.IsDomainError(ex))
        {
            Logger.LogWarning(ex, "Помилка БД {Number} перетворена на доменний виняток", ex.Number);
            throw SqlExceptionTranslator.Translate(ex);
        }
    }

    private string Where(string condition) =>
        _aliveFilter is null ? condition : $"{condition} AND {_aliveFilter}";

    public virtual Task<T?> GetByIdAsync(long id, CancellationToken ct = default) =>
        ExecuteAsync(() => Connection.QueryFirstOrDefaultAsync<T>(
            Command($"SELECT TOP (1) * FROM {_table} WHERE {Where($"{_idColumn} = @id")};",
                    new { id }, ct)), ct);

    public virtual async Task<IReadOnlyList<T>> GetPageAsync(int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize is < 1 or > 200) pageSize = 20;

        var sql = $"""
                   SELECT * FROM {_table}
                   {(_aliveFilter is null ? "" : $"WHERE {_aliveFilter}")}
                   ORDER BY {_idColumn}
                   OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;
                   """;

        var rows = await ExecuteAsync(() => Connection.QueryAsync<T>(
            Command(sql, new { skip = (page - 1) * pageSize, take = pageSize }, ct)), ct);

        return rows.ToList();
    }

    public virtual Task<bool> ExistsAsync(long id, CancellationToken ct = default) =>
        ExecuteAsync(() => Connection.ExecuteScalarAsync<bool>(
            Command($"SELECT CAST(COUNT(1) AS BIT) FROM {_table} WHERE {Where($"{_idColumn} = @id")};",
                    new { id }, ct)), ct);

    public virtual async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        // М'яке видалення, якщо таблиця його підтримує; інакше — фізичне.
        var sql = _aliveFilter is null
            ? $"DELETE FROM {_table} WHERE {_idColumn} = @id;"
            : $"UPDATE {_table} SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE {_idColumn} = @id AND IsDeleted = 0;";

        var affected = await ExecuteAsync(() => Connection.ExecuteAsync(Command(sql, new { id }, ct)), ct);
        return affected > 0;
    }

    /// <summary>Вставка залежить від набору стовпців — реалізується в конкретному репозиторії.</summary>
    public abstract Task<long> InsertAsync(T entity, CancellationToken ct = default);

    /// <summary>Оновлення залежить від набору стовпців — реалізується в конкретному репозиторії.</summary>
    public abstract Task<bool> UpdateAsync(T entity, CancellationToken ct = default);
}
