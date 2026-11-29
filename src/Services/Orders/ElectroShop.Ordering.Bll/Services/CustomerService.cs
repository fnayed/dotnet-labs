using System.Data;
using AutoMapper;
using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Dtos;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Domain.Exceptions;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Bll.Services;

public sealed class CustomerService : ICustomerService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ILogger<CustomerService> _logger;

    public CustomerService(IUnitOfWork uow, IMapper mapper, ILogger<CustomerService> logger)
    {
        _uow = uow;
        _mapper = mapper;
        _logger = logger;
    }

    public async Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var customer = await _uow.Customers.GetWithProfileAsync(id, ct)
                       ?? throw new NotFoundException("Покупця", id);

        return _mapper.Map<CustomerDto>(customer);
    }

    public async Task<IReadOnlyList<CustomerDto>> SearchAsync(
        string? name, int page, int pageSize, CancellationToken ct = default)
    {
        var customers = await _uow.Customers.SearchAsync(name, page, pageSize, ct);
        return customers.Select(_mapper.Map<CustomerDto>).ToList();
    }

    public async Task<CustomerDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct = default)
    {
        // Бізнес-валідація: унікальність e-mail перевіряємо до запису,
        // щоб повернути зрозумілу помилку замість порушення UNIQUE-індексу.
        if (await _uow.Customers.GetByEmailAsync(dto.Email, ct) is not null)
            throw new BusinessConflictException($"Покупець з e-mail '{dto.Email}' вже існує.");

        var customer = _mapper.Map<Customer>(dto);

        await _uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            customer.Id = await _uow.Customers.CreateAsync(customer, ct);
            await _uow.CommitAsync(ct);
        }
        catch
        {
            await _uow.RollbackAsync(ct);
            throw;
        }

        _logger.LogInformation("Створено покупця {CustomerId}", customer.Id);

        var created = await _uow.Customers.GetWithProfileAsync(customer.Id, ct) ?? customer;
        return _mapper.Map<CustomerDto>(created);
    }

    public async Task UpdateAsync(long id, UpdateCustomerDto dto, CancellationToken ct = default)
    {
        var customer = await _uow.Customers.GetByIdAsync(id, ct)
                       ?? throw new NotFoundException("Покупця", id);

        customer.FullName = dto.FullName;

        if (!await _uow.Customers.UpdateAsync(customer, ct))
            throw new NotFoundException("Покупця", id);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        if (await _uow.Customers.GetByIdAsync(id, ct) is null)
            throw new NotFoundException("Покупця", id);

        // Процедура сама відмовить, якщо в покупця є незавершені замовлення (→ 409).
        await _uow.Customers.SoftDeleteAsync(id, ct);
    }
}
