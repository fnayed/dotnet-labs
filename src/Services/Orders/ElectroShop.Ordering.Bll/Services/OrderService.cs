using System.Data;
using AutoMapper;
using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Dtos;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.Ordering.Domain.Constants;
using ElectroShop.Ordering.Domain.Enums;
using ElectroShop.Ordering.Domain.Exceptions;
using ElectroShop.Ordering.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Ordering.Bll.Services;

/// <summary>
/// Уся бізнес-логіка замовлень. Контролер лише викликає ці методи й не ухвалює рішень.
/// Транзакційні сценарії координуються через Unit of Work.
/// </summary>
public sealed class OrderService : IOrderService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ILogger<OrderService> _logger;

    public OrderService(IUnitOfWork uow, IMapper mapper, ILogger<OrderService> logger)
    {
        _uow = uow;
        _mapper = mapper;
        _logger = logger;
    }

    public async Task<OrderDto> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var order = await _uow.Orders.GetWithItemsAsync(id, ct)
                    ?? throw new NotFoundException("Замовлення", id);

        return _mapper.Map<OrderDto>(order);
    }

    public async Task<IReadOnlyList<OrderDto>> GetByCustomerAsync(
        long customerId, string? status, int page, int pageSize, CancellationToken ct = default)
    {
        if (status is not null && !IsKnownStatus(status))
            throw new DomainValidationException($"Невідомий статус '{status}'.");

        if (await _uow.Customers.GetByIdAsync(customerId, ct) is null)
            throw new NotFoundException("Покупця", customerId);

        var orders = await _uow.Orders.GetByCustomerAsync(customerId, status, page, pageSize, ct);
        return orders.Select(_mapper.Map<OrderDto>).ToList();
    }

    /// <summary>
    /// Створення замовлення: одна транзакція на весь агрегат.
    /// Назву й ціну товару беремо з локальної копії Каталогу і записуємо в позицію
    /// ЗНІМКОМ — за політикою дублювання з Лаб. 01.
    /// </summary>
    public async Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct = default)
    {
        // --- бізнес-валідація (рівень 2: потрібен стан БД) ---
        var customer = await _uow.Customers.GetWithProfileAsync(dto.CustomerId, ct)
                       ?? throw new NotFoundException("Покупця", dto.CustomerId);

        var requested = dto.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var products = await _uow.CatalogProducts.GetByIdsAsync(requested.Keys, ct);
        var byId = products.ToDictionary(p => p.Id);

        var missing = requested.Keys.Where(id => !byId.ContainsKey(id) || !byId[id].IsActive).ToArray();
        if (missing.Length > 0)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>
            {
                ["Items"] = new[] { $"Товари недоступні: {string.Join(", ", missing)}." }
            });
        }

        var address = dto.ShippingAddress ?? customer.Profile?.ShippingAddress;
        if (string.IsNullOrWhiteSpace(address))
            throw new DomainValidationException("Не вказано адресу доставки, а в профілі покупця її немає.");

        // --- транзакція: Orders + OrderItems (+ OrderPromotions) ---
        await _uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var order = new Order
            {
                OrderNumber = $"ORD-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                CustomerId = dto.CustomerId,
                StatusId = OrderStatus.Submitted,
                ShippingAddress = address!,
                TotalAmount = 0
            };

            order.Id = await _uow.Orders.InsertAsync(order, ct);

            foreach (var (productId, quantity) in requested)
            {
                var product = byId[productId];
                await _uow.Orders.AddItemAsync(new OrderItem
                {
                    OrderId = order.Id,
                    ProductId = product.Id,
                    ProductName = product.Name,   // ЗНІМОК назви
                    UnitPrice = product.Price,    // ЗНІМОК ціни
                    Quantity = quantity
                }, ct);
            }

            await _uow.Orders.RecalculateTotalAsync(order.Id, ct);

            if (!string.IsNullOrWhiteSpace(dto.PromotionCode))
                await _uow.Promotions.ApplyToOrderAsync(order.Id, dto.PromotionCode!, ct);

            await _uow.CommitAsync(ct);

            _logger.LogInformation("Створено замовлення {OrderId} для покупця {CustomerId}", order.Id, dto.CustomerId);

            var created = await _uow.Orders.GetWithItemsAsync(order.Id, ct) ?? order;
            return _mapper.Map<OrderDto>(created);
        }
        catch
        {
            await _uow.RollbackAsync(ct);   // будь-яка помилка відкочує всю транзакцію
            throw;
        }
    }

    /// <summary>
    /// НАЙВАЖЛИВІШИЙ СЦЕНАРІЙ: підтвердження замовлення.
    /// В одній транзакції працюють ДВА репозиторії:
    ///   1) CatalogProducts — списання залишку по кожній позиції;
    ///   2) Orders          — виклик процедури ord.usp_Order_ChangeStatus (Лаб. 01),
    ///      яка сама перевіряє допустимість переходу.
    /// Брак товару або недопустимий перехід → відкат обох змін.
    /// </summary>
    public async Task ConfirmAsync(long orderId, CancellationToken ct = default)
    {
        var order = await _uow.Orders.GetWithItemsAsync(orderId, ct)
                    ?? throw new NotFoundException("Замовлення", orderId);

        if (order.Items.Count == 0)
            throw new BusinessConflictException("Замовлення без позицій підтвердити не можна.");

        if (order.StatusId is OrderStatus.StockConfirmed or OrderStatus.Paid or OrderStatus.Shipped)
            throw new BusinessConflictException($"Замовлення вже підтверджено (поточний статус {order.StatusId}).");

        await _uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // 1) резервування залишків
            foreach (var item in order.Items)
            {
                var reserved = await _uow.CatalogProducts.TryRemoveStockAsync(item.ProductId, item.Quantity, ct);
                if (!reserved)
                {
                    // брак товару → відкат усього, що вже зроблено в цій транзакції
                    throw new BusinessConflictException(
                        $"Недостатньо товару '{item.ProductName}' (Id {item.ProductId}) для підтвердження замовлення.");
                }
            }

            // 2) перехід статусу; допустимість переходу перевіряє процедура з Лаб. 01
            if (order.StatusId == OrderStatus.Submitted)
                await _uow.Orders.ChangeStatusAsync(orderId, OrderStatusCodes.AwaitingValidation, "Автопідтвердження", ct);

            await _uow.Orders.ChangeStatusAsync(orderId, OrderStatusCodes.StockConfirmed, "Залишки зарезервовано", ct);

            await _uow.CommitAsync(ct);
            _logger.LogInformation("Замовлення {OrderId} підтверджено", orderId);
        }
        catch
        {
            await _uow.RollbackAsync(ct);   // статус і залишки повертаються назад
            throw;
        }
    }

    public async Task ChangeStatusAsync(long orderId, ChangeOrderStatusDto dto, CancellationToken ct = default)
    {
        if (!IsKnownStatus(dto.Status))
            throw new DomainValidationException($"Невідомий статус '{dto.Status}'.");

        if (await _uow.Orders.GetStatusCodeAsync(orderId, ct) is null)
            throw new NotFoundException("Замовлення", orderId);

        await _uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await _uow.Orders.ChangeStatusAsync(orderId, dto.Status, dto.Reason, ct);
            await _uow.CommitAsync(ct);
        }
        catch
        {
            await _uow.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<IReadOnlyList<OrderStatusHistoryDto>> GetHistoryAsync(long orderId, CancellationToken ct = default)
    {
        if (!await _uow.Orders.ExistsAsync(orderId, ct))
            throw new NotFoundException("Замовлення", orderId);

        var history = await _uow.Orders.GetStatusHistoryAsync(orderId, ct);
        return history.Select(_mapper.Map<OrderStatusHistoryDto>).ToList();
    }

    private static bool IsKnownStatus(string status) =>
        Enum.TryParse<OrderStatus>(status, ignoreCase: false, out _);
}
