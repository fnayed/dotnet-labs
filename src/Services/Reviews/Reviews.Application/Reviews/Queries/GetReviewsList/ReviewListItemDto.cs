namespace Reviews.Application.Reviews.Queries.GetReviewsList;

/// <summary>Проєкція для списку: з БД вибираються лише потрібні поля.</summary>
public class ReviewListItemDto
{
    public string Id { get; set; } = "";
    public long ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public int Rating { get; set; }
    public string? Text { get; set; }
    public string Status { get; set; } = "";
    public int CommentsCount { get; set; }
    public bool HasPhotos { get; set; }
    public DateTime CreatedAt { get; set; }
}
