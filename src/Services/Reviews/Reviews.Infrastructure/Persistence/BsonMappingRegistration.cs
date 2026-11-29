using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using Reviews.Domain.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;

namespace Reviews.Infrastructure.Persistence;

/// <summary>
/// Мапінг BSON налаштовується ТУТ, в Infrastructure, через BsonClassMap —
/// доменні класи лишаються без жодного атрибута MongoDB.
/// Реєструється один раз під час старту, до першого звернення до бази.
/// </summary>
public static class BsonMappingRegistration
{
    private static bool _registered;
    private static readonly object Gate = new();

    public static void Register()
    {
        lock (Gate)
        {
            if (_registered) return;
            _registered = true;

            // Єдина конвенція імен полів — camelCase, як у документі з Лаб. 01.
            ConventionRegistry.Register(
                "electroshop-reviews",
                new ConventionPack
                {
                    new CamelCaseElementNameConvention(),
                    new IgnoreExtraElementsConvention(true),      // гнучка схема NoSQL
                    new EnumRepresentationConvention(BsonType.String)
                },
                _ => true);

            RegisterReview();
            RegisterComment();
            RegisterDiscussion();
            RegisterValueObjects();
        }
    }

    private static void RegisterReview()
    {
        if (BsonClassMap.IsClassMapRegistered(typeof(Review))) return;

        BsonClassMap.RegisterClassMap<Review>(cm =>
        {
            cm.AutoMap();
            cm.MapIdMember(r => r.Id);                                  // ObjectId → _id
            cm.SetIgnoreExtraElements(true);

            // Приватне поле зі списком коментарів зберігається як масив comments.
            cm.MapField("_comments").SetElementName("comments");
            cm.MapField("_photos").SetElementName("photos");

            // Публічні обчислювані колекції в документ не пишемо.
            cm.UnmapMember(r => r.Comments);
            cm.UnmapMember(r => r.Photos);

            cm.MapProperty(r => r.Status).SetSerializer(new EnumSerializer<ReviewStatus>(BsonType.String));
            cm.MapProperty(r => r.CreatedAt).SetSerializer(new DateTimeSerializer(DateTimeKind.Utc));

            cm.SetIgnoreExtraElements(true);
        });
    }

    private static void RegisterComment()
    {
        if (BsonClassMap.IsClassMapRegistered(typeof(Comment))) return;

        BsonClassMap.RegisterClassMap<Comment>(cm =>
        {
            cm.AutoMap();
            cm.SetIgnoreExtraElements(true);
            cm.MapProperty(c => c.CreatedAt).SetSerializer(new DateTimeSerializer(DateTimeKind.Utc));
        });
    }

    private static void RegisterDiscussion()
    {
        if (BsonClassMap.IsClassMapRegistered(typeof(Discussion))) return;

        BsonClassMap.RegisterClassMap<Discussion>(cm =>
        {
            cm.AutoMap();
            cm.MapIdMember(d => d.Id);
            cm.SetIgnoreExtraElements(true);
        });
    }

    /// <summary>
    /// Value Objects незмінні й не мають setter-ів, тому створюються
    /// КОНСТРУКТОРОМ (MapCreator), а не присвоюванням властивостей.
    /// </summary>
    private static void RegisterValueObjects()
    {
        if (!BsonClassMap.IsClassMapRegistered(typeof(ValueObject)))
            BsonClassMap.RegisterClassMap<ValueObject>(cm => cm.SetIsRootClass(false));

        if (!BsonClassMap.IsClassMapRegistered(typeof(Author)))
            BsonClassMap.RegisterClassMap<Author>(cm =>
            {
                cm.AutoMap();
                cm.MapMember(a => a.CustomerId).SetElementName("customerId");
                cm.MapMember(a => a.DisplayName).SetElementName("displayName");
                cm.MapMember(a => a.IsVerifiedBuyer).SetElementName("isVerifiedBuyer");
                cm.MapCreator(a => new Author(a.CustomerId, a.DisplayName, a.IsVerifiedBuyer));
            });

        if (!BsonClassMap.IsClassMapRegistered(typeof(ProductRef)))
            BsonClassMap.RegisterClassMap<ProductRef>(cm =>
            {
                cm.AutoMap();
                cm.MapMember(p => p.ProductId).SetElementName("productId");
                cm.MapMember(p => p.ProductName).SetElementName("productName");
                cm.MapCreator(p => new ProductRef(p.ProductId, p.ProductName));
            });

        if (!BsonClassMap.IsClassMapRegistered(typeof(Rating)))
            BsonClassMap.RegisterClassMap<Rating>(cm =>
            {
                cm.AutoMap();
                cm.MapMember(r => r.Value).SetElementName("value");
                cm.UnmapMember(r => r.IsPositive);           // обчислюване, у документ не пишемо
                cm.MapCreator(r => new Rating(r.Value));
            });
    }
}
