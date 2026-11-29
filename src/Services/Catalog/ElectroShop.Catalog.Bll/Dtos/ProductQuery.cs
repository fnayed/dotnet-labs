using System.ComponentModel.DataAnnotations;

namespace ElectroShop.Catalog.Bll.Dtos;

/// <summary>Контракт запиту колекції: пагінація, фільтрація, сортування.</summary>
public class ProductQuery
{
    public const int MaxPageSize = 100;

    private int _page = 1;
    private int _pageSize = 20;

    [Range(1, int.MaxValue, ErrorMessage = "page починається з 1.")]
    public int Page
    {
        get => _page;
        set => _page = value < 1 ? 1 : value;
    }

    [Range(1, MaxPageSize)]
    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value switch { < 1 => 20, > MaxPageSize => MaxPageSize, _ => value };
    }

    [StringLength(200)]
    public string? Search { get; set; }

    public int? BrandId { get; set; }
    public int? CategoryId { get; set; }

    [Range(0, 9_999_999)]
    public decimal? MinPrice { get; set; }

    [Range(0, 9_999_999)]
    public decimal? MaxPrice { get; set; }

    public bool OnlyInStock { get; set; }

    /// <summary>Дозволені поля: name, price, created, stock.</summary>
    [StringLength(20)]
    public string SortBy { get; set; } = "name";

    /// <summary>asc | desc</summary>
    [StringLength(4)]
    public string SortDir { get; set; } = "asc";

    public bool Descending => string.Equals(SortDir, "desc", StringComparison.OrdinalIgnoreCase);
    public int Skip => (Page - 1) * PageSize;
}
