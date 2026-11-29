using System.ComponentModel.DataAnnotations;

namespace ElectroShop.Catalog.Bll.Dtos;

public class ProductListItemDto
{
    public long Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public string? BrandName { get; set; }
    public bool IsActive { get; set; }
    public decimal? AverageRating { get; set; }
}

public class ProductDto : ProductListItemDto
{
    public int ReviewsCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public ProductDetailDto? Detail { get; set; }
    public List<ProductImageDto> Images { get; set; } = new();
    public List<ProductCategoryDto> Categories { get; set; } = new();
}

public class ProductDetailDto
{
    public string? Description { get; set; }
    public int? WeightGrams { get; set; }
    public byte WarrantyMonths { get; set; }
    public string? SpecsJson { get; set; }
}

public class ProductImageDto
{
    public long Id { get; set; }
    public string Url { get; set; } = "";
    public string? Alt { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Проєкція проміжної сутності M:N разом із її власним полем AddedAt.</summary>
public class ProductCategoryDto
{
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public DateTime AddedAt { get; set; }
    public bool IsPrimary { get; set; }
}

/// <summary>Прості правила — DataAnnotations; складні — у FluentValidation.</summary>
public class CreateProductDto
{
    [Required(ErrorMessage = "SKU обов'язковий."), StringLength(64, MinimumLength = 3)]
    public string Sku { get; set; } = "";

    [Required(ErrorMessage = "Назва обов'язкова."), StringLength(200, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Range(0.01, 9_999_999, ErrorMessage = "Ціна має бути більшою за нуль.")]
    public decimal Price { get; set; }

    [Range(0, int.MaxValue)]
    public int StockQuantity { get; set; }

    [Range(1, int.MaxValue)]
    public int BrandId { get; set; }

    public int? PrimaryCategoryId { get; set; }

    [StringLength(4000)]
    public string? Description { get; set; }

    [Range(1, 1_000_000)]
    public int? WeightGrams { get; set; }

    [Range(0, 120)]
    public byte WarrantyMonths { get; set; } = 12;

    [Url, StringLength(400)]
    public string? ImageUrl { get; set; }
}

public class UpdateProductDto
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Range(0.01, 9_999_999)]
    public decimal Price { get; set; }
}

public class ChangeStockDto
{
    [Range(1, 100_000, ErrorMessage = "Кількість має бути від 1 до 100000.")]
    public int Quantity { get; set; }
}

public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int? ParentCategoryId { get; set; }
}
