using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Infrastructure.Persistence;

namespace Reviews.WebApi.Messaging;

/// <summary>Журнал оброблених подій у MongoDB — ідемпотентність споживача.</summary>
public interface IProcessedEventStore
{
    Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default);
}

public sealed class MongoProcessedEventStore : IProcessedEventStore
{
    private const int DuplicateKeyCode = 11000;

    private readonly IMongoCollection<BsonDocument> _collection;
    private readonly ILogger<MongoProcessedEventStore> _logger;

    public MongoProcessedEventStore(MongoDbContext context, ILogger<MongoProcessedEventStore> logger)
    {
        _collection = context.Database.GetCollection<BsonDocument>("processedEvents");
        _logger = logger;

        // Унікальний індекс по _id створюється автоматично; TTL прибирає старі
        // записи, щоб колекція не росла нескінченно.
        _collection.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("processedAt"),
            new CreateIndexOptions { Name = "ttl_processed", ExpireAfter = TimeSpan.FromDays(30) }));
    }

    public async Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default)
    {
        try
        {
            await _collection.InsertOneAsync(new BsonDocument
            {
                ["_id"] = eventId.ToString(),
                ["eventType"] = eventType,
                ["processedAt"] = DateTime.UtcNow
            }, cancellationToken: ct);

            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Code == DuplicateKeyCode)
        {
            _logger.LogInformation("Дублікат події {EventId} ({EventType}) — пропускаємо", eventId, eventType);
            return false;
        }
    }
}
