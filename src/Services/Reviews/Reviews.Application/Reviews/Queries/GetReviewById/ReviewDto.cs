namespace Reviews.Application.Reviews.Queries.GetReviewById;

/// <summary>Повний DTO відгуку: ObjectId → string, VO розгорнуті в плоскі поля.</summary>
public class ReviewDto
{
    public string Id { get; set; } = "";
    public long ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string AuthorId { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public bool IsVerifiedBuyer { get; set; }
    public int Rating { get; set; }
    public string? Text { get; set; }
    public string Status { get; set; } = "";
    public string? DiscussionId { get; set; }
    public long Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public List<string> Photos { get; set; } = new();
    public List<CommentDto> Comments { get; set; } = new();
}

public class CommentDto
{
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int Likes { get; set; }
}
