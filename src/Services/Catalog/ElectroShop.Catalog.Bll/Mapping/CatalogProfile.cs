using AutoMapper;
using ElectroShop.Catalog.Bll.Dtos;
using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Bll.Mapping;

/// <summary>Централізований профіль мапінгу Entity ↔ DTO.</summary>
public sealed class CatalogProfile : Profile
{
    public CatalogProfile()
    {
        CreateMap<Product, ProductListItemDto>()
            .ForMember(d => d.BrandName, o => o.MapFrom(s => s.Brand != null ? s.Brand.Name : null));

        CreateMap<Product, ProductDto>()
            .ForMember(d => d.BrandName, o => o.MapFrom(s => s.Brand != null ? s.Brand.Name : null))
            .ForMember(d => d.Categories, o => o.MapFrom(s => s.ProductCategories));

        CreateMap<ProductDetail, ProductDetailDto>();
        CreateMap<ProductImage, ProductImageDto>();

        CreateMap<ProductCategory, ProductCategoryDto>()
            .ForMember(d => d.CategoryName, o => o.MapFrom(s => s.Category != null ? s.Category.Name : ""));

        CreateMap<Category, CategoryDto>();
    }
}
