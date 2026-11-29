using MongoDB.Bson;

namespace Reviews.Domain.Common;

/// <summary>
/// Базова сутність, адаптована під MongoDB: ідентифікатор ObjectId, аудитні
/// позначки та Version для оптимістичної конкурентності.
/// Setter-и закриті — стан змінюється лише методами нащадків.
/// </summary>
public abstract class BaseEntity
{
    public ObjectId Id { get; protected set; }

    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; protected set; }

    /// <summary>Версія документа: оновлення застосовується лише до очікуваної версії.</summary>
    public long Version { get; protected set; }

    /// <summary>Позначає сутність зміненою й піднімає версію.</summary>
    protected void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        Version++;
    }
}
