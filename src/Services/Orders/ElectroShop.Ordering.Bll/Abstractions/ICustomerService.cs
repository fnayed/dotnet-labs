using ElectroShop.Ordering.Bll.Dtos;

namespace ElectroShop.Ordering.Bll.Abstractions;

public interface ICustomerService
{
    Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<CustomerDto>> SearchAsync(string? name, int page, int pageSize, CancellationToken ct = default);

    Task<CustomerDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct = default);

    Task UpdateAsync(long id, UpdateCustomerDto dto, CancellationToken ct = default);

    Task DeleteAsync(long id, CancellationToken ct = default);
}
