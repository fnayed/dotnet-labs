using System.Data;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Dal.Infrastructure;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Dal.Repositories;

/// <summary>
/// Репозиторій покупців на ЧИСТОМУ ADO.NET (Microsoft.Data.SqlClient): SqlCommand,
/// параметри та ручне читання через SqlDataReader — без сторонніх бібліотек.
/// Свідомо НЕ успадковує BaseDapperRepository / IGenericRepository: мета цього класу —
/// показати «ручну» роботу з провайдером, а не перевикористати універсальний CRUD.
///
/// З'єднання і транзакцію отримує від Unit of Work через IDbSession, тому працює
/// в тій самій транзакції, що й Dapper-репозиторії.
/// </summary>
public sealed class CustomerRepository : ICustomerRepository
{
    private readonly IDbSession _session;
    private readonly ILogger<CustomerRepository> _logger;

    public CustomerRepository(IDbSession session, ILogger<CustomerRepository> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <summary>Створює команду на спільному з'єднанні та поточній транзакції Unit of Work.</summary>
    private async Task<SqlCommand> CreateCommandAsync(string sql, CancellationToken ct, CommandType type = CommandType.Text)
    {
        await _session.EnsureOpenAsync(ct).ConfigureAwait(false);

        var command = (SqlCommand)_session.Connection.CreateCommand();
        command.CommandText = sql;
        command.CommandType = type;
        command.Transaction = (SqlTransaction?)_session.Transaction;   // поточна транзакція UoW (або null)
        return command;
    }

    private static Customer ReadCustomer(SqlDataReader reader) => new()
    {
        Id = reader.GetInt64(reader.GetOrdinal("Id")),
        Email = reader.GetString(reader.GetOrdinal("Email")),
        FullName = reader.GetString(reader.GetOrdinal("FullName")),
        CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
        CreatedBy = reader.GetString(reader.GetOrdinal("CreatedBy")),
        UpdatedAt = reader.IsDBNull(reader.GetOrdinal("UpdatedAt")) ? null : reader.GetDateTime(reader.GetOrdinal("UpdatedAt")),
        UpdatedBy = reader.IsDBNull(reader.GetOrdinal("UpdatedBy")) ? null : reader.GetString(reader.GetOrdinal("UpdatedBy")),
        IsDeleted = reader.GetBoolean(reader.GetOrdinal("IsDeleted")),
        RowVer = reader.IsDBNull(reader.GetOrdinal("RowVer")) ? null : (byte[])reader["RowVer"]
    };

    private const string CustomerColumns =
        "Id, Email, FullName, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, IsDeleted, RowVer";

    public async Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        await using var command = await CreateCommandAsync(
            $"SELECT TOP (1) {CustomerColumns} FROM ord.Customers WHERE Id = @id AND IsDeleted = 0;", ct);

        command.Parameters.Add("@id", SqlDbType.BigInt).Value = id;   // лише параметр, жодної конкатенації

        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? ReadCustomer(reader) : null;
    }

    public async Task<Customer?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        await using var command = await CreateCommandAsync(
            $"SELECT TOP (1) {CustomerColumns} FROM ord.Customers WHERE Email = @email AND IsDeleted = 0;", ct);

        // Значення з апострофом (O'Brien) безпечне саме тому, що передається параметром.
        command.Parameters.Add("@email", SqlDbType.NVarChar, 256).Value = email;

        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? ReadCustomer(reader) : null;
    }

    /// <summary>Покупець + профіль (1:1): два набори результатів в одній команді.</summary>
    public async Task<Customer?> GetWithProfileAsync(long id, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT TOP (1) Id, Email, FullName, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, IsDeleted, RowVer
                           FROM   ord.Customers WHERE Id = @id AND IsDeleted = 0;

                           SELECT TOP (1) CustomerId, Phone, ShippingAddress, City, PostalCode, MarketingOptIn
                           FROM   ord.CustomerProfiles WHERE CustomerId = @id;
                           """;

        await using var command = await CreateCommandAsync(sql, ct);
        command.Parameters.Add("@id", SqlDbType.BigInt).Value = id;

        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
            return null;

        var customer = ReadCustomer(reader);

        if (await reader.NextResultAsync(ct).ConfigureAwait(false)
            && await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            customer.Profile = new CustomerProfile
            {
                CustomerId = reader.GetInt64(reader.GetOrdinal("CustomerId")),
                Phone = reader.IsDBNull(reader.GetOrdinal("Phone")) ? null : reader.GetString(reader.GetOrdinal("Phone")),
                ShippingAddress = reader.GetString(reader.GetOrdinal("ShippingAddress")),
                City = reader.GetString(reader.GetOrdinal("City")),
                PostalCode = reader.IsDBNull(reader.GetOrdinal("PostalCode")) ? null : reader.GetString(reader.GetOrdinal("PostalCode")),
                MarketingOptIn = reader.GetBoolean(reader.GetOrdinal("MarketingOptIn"))
            };
        }

        return customer;
    }

    public async Task<IReadOnlyList<Customer>> SearchAsync(
        string? namePart, int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize is < 1 or > 200) pageSize = 20;

        const string sql = $"""
                            SELECT {CustomerColumns}
                            FROM   ord.Customers
                            WHERE  IsDeleted = 0
                              AND  (@namePart IS NULL OR FullName LIKE @pattern)
                            ORDER  BY Id
                            OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;
                            """;

        await using var command = await CreateCommandAsync(sql, ct);
        command.Parameters.Add("@namePart", SqlDbType.NVarChar, 200).Value = (object?)namePart ?? DBNull.Value;
        command.Parameters.Add("@pattern", SqlDbType.NVarChar, 202).Value =
            namePart is null ? DBNull.Value : EscapeLike(namePart) + "%";
        command.Parameters.Add("@skip", SqlDbType.Int).Value = (page - 1) * pageSize;
        command.Parameters.Add("@take", SqlDbType.Int).Value = pageSize;

        var result = new List<Customer>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            result.Add(ReadCustomer(reader));

        return result;
    }

    /// <summary>Екранує службові символи LIKE; від ін'єкцій захищає параметризація, а це — коректність пошуку.</summary>
    private static string EscapeLike(string value) =>
        value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");

    /// <summary>
    /// Створення покупця разом із профілем через збережувану процедуру ord.usp_Customer_Upsert
    /// (вона ідемпотентна за e-mail і працює у власній транзакції).
    /// </summary>
    public async Task<long> CreateAsync(Customer customer, CancellationToken ct = default)
    {
        await using var command = await CreateCommandAsync("ord.usp_Customer_Upsert", ct, CommandType.StoredProcedure);

        var idParameter = command.Parameters.Add("@CustomerId", SqlDbType.BigInt);
        idParameter.Direction = ParameterDirection.InputOutput;
        idParameter.Value = DBNull.Value;

        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = customer.Email;
        command.Parameters.Add("@FullName", SqlDbType.NVarChar, 200).Value = customer.FullName;
        command.Parameters.Add("@Phone", SqlDbType.NVarChar, 32).Value = (object?)customer.Profile?.Phone ?? DBNull.Value;
        command.Parameters.Add("@ShippingAddress", SqlDbType.NVarChar, 400).Value = customer.Profile?.ShippingAddress ?? "";
        command.Parameters.Add("@City", SqlDbType.NVarChar, 100).Value = customer.Profile?.City ?? "";
        command.Parameters.Add("@PostalCode", SqlDbType.NVarChar, 16).Value = (object?)customer.Profile?.PostalCode ?? DBNull.Value;

        try
        {
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (SqlException ex) when (SqlExceptionTranslator.IsDomainError(ex))
        {
            _logger.LogWarning(ex, "Помилка БД {Number} під час створення покупця", ex.Number);
            throw SqlExceptionTranslator.Translate(ex);
        }

        return idParameter.Value is long id ? id : 0;
    }

    public async Task<bool> UpdateAsync(Customer customer, CancellationToken ct = default)
    {
        const string sql = """
                           UPDATE ord.Customers
                           SET    FullName  = @fullName,
                                  UpdatedAt = SYSUTCDATETIME(),
                                  UpdatedBy = SUSER_SNAME()
                           WHERE  Id = @id AND IsDeleted = 0;
                           """;

        await using var command = await CreateCommandAsync(sql, ct);
        command.Parameters.Add("@id", SqlDbType.BigInt).Value = customer.Id;
        command.Parameters.Add("@fullName", SqlDbType.NVarChar, 200).Value = customer.FullName;

        try
        {
            return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0;
        }
        catch (SqlException ex) when (SqlExceptionTranslator.IsDomainError(ex))
        {
            throw SqlExceptionTranslator.Translate(ex);
        }
    }

    /// <summary>М'яке видалення через процедуру (вона ж перевіряє незавершені замовлення).</summary>
    public async Task<bool> SoftDeleteAsync(long id, CancellationToken ct = default)
    {
        await using var command = await CreateCommandAsync("ord.usp_Customer_SoftDelete", ct, CommandType.StoredProcedure);
        command.Parameters.Add("@CustomerId", SqlDbType.BigInt).Value = id;

        try
        {
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (SqlException ex) when (SqlExceptionTranslator.IsDomainError(ex))
        {
            throw SqlExceptionTranslator.Translate(ex);
        }
    }
}
