using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Seeding;

public interface IDataSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

/// <summary>
/// Ідемпотентний сідінг: якщо колекція вже наповнена — виходимо.
/// Вставка bulk-операцією InsertManyAsync.
/// </summary>
public sealed class ReviewSeeder : IDataSeeder
{
    private readonly MongoDbContext _context;
    private readonly ILogger<ReviewSeeder> _logger;

    public ReviewSeeder(MongoDbContext context, ILogger<ReviewSeeder> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await _context.Reviews.Find(FilterDefinition<Review>.Empty).AnyAsync(ct))
        {
            _logger.LogInformation("Сідінг пропущено: колекція reviews уже наповнена");
            return;                                           // уже наповнено
        }

        var laptop = new ProductRef(1, "Ноутбук X15 16/512");
        var headphones = new ProductRef(3, "Навушники Q35 Bluetooth");
        var phone = new ProductRef(2, "Смартфон A54 8/256");

        var first = new Review(laptop, new Author("u-17", "Олена", true), new Rating(5), "Чудовий екран");
        first.AddPhoto("https://cdn.electroshop.ua/r/1.webp");
        first.Publish();
        first.AddComment("Андрій", "Згоден");

        var second = new Review(laptop, new Author("u-21", "Андрій", true), new Rating(4), "Трохи важкий");
        second.Publish();

        // Документ із іншим набором полів — гнучка схема NoSQL.
        var third = new Review(headphones, new Author("u-33", "Ірина"), new Rating(3));

        var fourth = new Review(phone, new Author("u-17", "Олена", true), new Rating(4), "Батарея тримає добре");
        fourth.Publish();

        await _context.Reviews.InsertManyAsync(new[] { first, second, third, fourth }, cancellationToken: ct);

        var discussion = new Discussion(laptop, "Чи тягне X15 сучасні ігри?");
        discussion.RegisterMessage();
        await _context.Discussions.InsertOneAsync(discussion, cancellationToken: ct);

        _logger.LogInformation("Сідінг завершено: додано 4 відгуки та 1 обговорення");
    }
}
