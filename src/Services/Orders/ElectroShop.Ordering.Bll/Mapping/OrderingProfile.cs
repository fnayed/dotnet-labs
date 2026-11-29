using AutoMapper;
using ElectroShop.Ordering.Bll.Dtos;
using ElectroShop.Ordering.Domain.Models;

namespace ElectroShop.Ordering.Bll.Mapping;

/// <summary>
/// Центральний профіль мапінгу BLL: моделі домену ↔ DTO.
/// Конфігурацію перевіряє AssertConfigurationIsValid() під час старту в Development.
/// </summary>
public sealed class OrderingProfile : Profile
{
    public OrderingProfile()
    {
        CreateMap<CustomerProfile, CustomerProfileDto>();

        CreateMap<Customer, CustomerDto>();

        CreateMap<CreateCustomerDto, Customer>()
            .ForMember(d => d.Profile, o => o.MapFrom(s => new CustomerProfile
            {
                Phone = s.Phone,
                ShippingAddress = s.ShippingAddress,
                City = s.City,
                PostalCode = s.PostalCode
            }))
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.CreatedAt, o => o.Ignore())
            .ForMember(d => d.CreatedBy, o => o.Ignore())
            .ForMember(d => d.UpdatedAt, o => o.Ignore())
            .ForMember(d => d.UpdatedBy, o => o.Ignore())
            .ForMember(d => d.IsDeleted, o => o.Ignore())
            .ForMember(d => d.RowVer, o => o.Ignore());

        CreateMap<OrderItem, OrderItemDto>();

        CreateMap<Order, OrderDto>()
            .ForMember(d => d.Status, o => o.MapFrom(s => s.StatusId.ToString()))
            .ForMember(d => d.PayableAmount, o => o.MapFrom(s => s.TotalAmount - s.DiscountAmount));

        CreateMap<OrderStatusHistoryEntry, OrderStatusHistoryDto>();

        CreateMap<CatalogProduct, CatalogProductDto>();
    }
}
