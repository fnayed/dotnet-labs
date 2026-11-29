using Microsoft.Data.SqlClient;

namespace ElectroShop.Ordering.Api.Messaging;

/// <summary>
/// Журнал оброблених подій — основа ідемпотентності споживача.
/// RabbitMQ гарантує доставку «щонайменше один раз»: те саме повідомлення
/// може прийти повторно навіть без збою обробника (наприклад, якщо з'єднання
/// обірвалося після обробки, але до ack).
/// </summary>
public interface IProcessedEventStore
{
    /// <summary>
    /// Реєструє подію як оброблену. Повертає false, якщо EventId уже є —
    /// тоді обробку треба пропустити.
    /// </summary>
    Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default);
}

public sealed class SqlProcessedEventStore : IProcessedEventStore
{
    private const int UniqueConstraintViolation = 2627;
    private const int DuplicateKey = 2601;

    private readonly string _connectionString;
    private readonly ILogger<SqlProcessedEventStore> _logger;

    public SqlProcessedEventStore(IConfiguration configuration, ILogger<SqlProcessedEventStore> logger)
    {
        _connectionString = configuration.GetConnectionString("OrderingDb")
            ?? throw new InvalidOperationException("Не задано рядок підключення OrderingDb.");
        _logger = logger;
    }

    public async Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default)
    {
        const string sql = """
                           INSERT INTO ord.ProcessedEvents (EventId, EventType, ProcessedAt)
                           VALUES (@eventId, @eventType, SYSUTCDATETIME());
                           """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@eventId", eventId);
        command.Parameters.AddWithValue("@eventType", eventType);

        try
        {
            await command.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number is UniqueConstraintViolation or DuplicateKey)
        {
            // Порушення PRIMARY KEY означає «вже оброблено».
            _logger.LogInformation("Дублікат події {EventId} ({EventType}) — пропускаємо", eventId, eventType);
            return false;
        }
    }
}
