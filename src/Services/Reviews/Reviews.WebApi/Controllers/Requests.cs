using System.ComponentModel.DataAnnotations;

namespace Reviews.WebApi.Controllers;

/// <summary>Тіло POST /api/reviews — мапиться в CreateReviewCommand через AutoMapper.</summary>
public class CreateReviewRequest
{
    [Required]
    public long ProductId { get; set; }

    [Required, StringLength(200)]
    public string ProductName { get; set; } = "";

    [Required, StringLength(64)]
    public string CustomerId { get; set; } = "";

    [Required, StringLength(100)]
    public string DisplayName { get; set; } = "";

    public bool IsVerifiedBuyer { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [StringLength(2000)]
    public string? Text { get; set; }

    public List<string>? Photos { get; set; }
}

public class UpdateReviewRequest
{
    [Range(1, 5)]
    public int Rating { get; set; }

    [StringLength(2000)]
    public string? Text { get; set; }
}

public class AddCommentRequest
{
    [Required, StringLength(100)]
    public string Author { get; set; } = "";

    [Required, StringLength(1000)]
    public string Text { get; set; } = "";
}
