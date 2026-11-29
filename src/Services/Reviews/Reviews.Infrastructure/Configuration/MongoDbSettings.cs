namespace Reviews.Infrastructure.Configuration;

/// <summary>
/// Налаштування підключення (секція MongoDb в appsettings.{Environment}.json).
/// Параметри пулу й таймаутів задаються в самому рядку підключення
/// (maxPoolSize, serverSelectionTimeoutMS).
/// </summary>
public sealed class MongoDbSettings
{
    public const string SectionName = "MongoDb";

    public string ConnectionString { get; set; } = "mongodb://localhost:27017/?maxPoolSize=100&serverSelectionTimeoutMS=5000";
    public string DatabaseName { get; set; } = "electroshop_reviews";
    public string ReviewsCollection { get; set; } = "reviews";
    public string DiscussionsCollection { get; set; } = "discussions";

    /// <summary>Сідінг демонстраційних даних можна вимкнути в production.</summary>
    public bool SeedData { get; set; } = true;
}
