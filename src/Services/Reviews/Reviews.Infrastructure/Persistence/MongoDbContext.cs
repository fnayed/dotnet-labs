using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Driver.Core.Extensions.DiagnosticSources;
using Reviews.Domain.Entities;
using Reviews.Infrastructure.Configuration;

namespace Reviews.Infrastructure.Persistence;

/// <summary>
/// Контекст MongoDB: отримує IMongoDatabase за налаштуваннями через IOptions
/// і надає типізовані колекції доменних сутностей.
/// Єдине місце, де створюється MongoClient — реєструється Singleton, бо
/// драйвер сам керує пулом з'єднань.
/// </summary>
public sealed class MongoDbContext
{
    private readonly MongoDbSettings _settings;

    public MongoDbContext(IOptions<MongoDbSettings> options)
    {
        _settings = options.Value;

        // Лаб. 05: підписка драйвера MongoDB на трасування — кожна команда
        // стає окремим span в OpenTelemetry (пакет
        // MongoDB.Driver.Core.Extensions.DiagnosticSources).
        var clientSettings = MongoClientSettings.FromConnectionString(_settings.ConnectionString);
        clientSettings.ClusterConfigurator = cb =>
            cb.Subscribe(new DiagnosticsActivityEventSubscriber(
                new InstrumentationOptions { CaptureCommandText = true }));

        Client = new MongoClient(clientSettings);
        Database = Client.GetDatabase(_settings.DatabaseName);
    }

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }

    public IMongoCollection<Review> Reviews => Database.GetCollection<Review>(_settings.ReviewsCollection);

    public IMongoCollection<Discussion> Discussions => Database.GetCollection<Discussion>(_settings.DiscussionsCollection);

    /// <summary>
    /// Сесія для операцій над кількома документами (Unit of Work на транзакціях
    /// MongoDB). Транзакції потребують replica set — для локальної розробки
    /// достатньо одновузлового replica set у Docker.
    /// </summary>
    public Task<IClientSessionHandle> StartSessionAsync(CancellationToken ct = default)
        => Client.StartSessionAsync(cancellationToken: ct);
}
