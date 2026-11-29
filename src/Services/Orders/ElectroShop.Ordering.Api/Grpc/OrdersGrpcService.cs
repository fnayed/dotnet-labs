using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Domain.Exceptions;
using ElectroShop.Ordering.Grpc;
using Grpc.Core;

namespace ElectroShop.Ordering.Api.Grpc;

/// <summary>
/// gRPC-адаптер над IOrderService (Лаб. 02). Бізнес-логіка не дублюється —
/// це той самий сервіс, що й за REST-контролером.
/// </summary>
public sealed class OrdersGrpcService : OrdersService.OrdersServiceBase
{
    private readonly IOrderService _orders;

    public OrdersGrpcService(IOrderService orders) => _orders = orders;

    public override async Task<OrderReply> GetOrder(GetOrderRequest request, ServerCallContext context)
    {
        if (request.Id <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Id замовлення має бути додатним."));

        try
        {
            var dto = await _orders.GetByIdAsync(request.Id, context.CancellationToken);

            var reply = new OrderReply
            {
                Id = dto.Id,
                OrderNumber = dto.OrderNumber,
                CustomerId = dto.CustomerId,
                Status = dto.Status,
                OrderDate = dto.OrderDate.ToString("O"),
                TotalAmount = (double)dto.TotalAmount,
                DiscountAmount = (double)dto.DiscountAmount,
                PayableAmount = (double)dto.PayableAmount
            };

            reply.Items.AddRange(dto.Items.Select(i => new OrderItemReply
            {
                ProductId = i.ProductId,
                ProductName = i.ProductName,       // знімок на момент замовлення
                UnitPrice = (double)i.UnitPrice,
                Quantity = i.Quantity,
                LineTotal = (double)i.LineTotal
            }));

            return reply;
        }
        catch (NotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
        catch (BusinessConflictException ex)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, ex.Message));
        }
        catch (DomainValidationException ex)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, ex.Message));
        }
    }

    public override async Task<OrderHistoryReply> GetOrderHistory(GetOrderRequest request, ServerCallContext context)
    {
        try
        {
            var history = await _orders.GetHistoryAsync(request.Id, context.CancellationToken);

            var reply = new OrderHistoryReply();
            reply.Changes.AddRange(history.Select(h => new OrderStatusChangeReply
            {
                FromStatus = h.FromStatus ?? string.Empty,
                ToStatus = h.ToStatus,
                ChangedAt = h.ChangedAt.ToString("O"),
                ChangedBy = h.ChangedBy,
                Reason = h.Reason ?? string.Empty
            }));

            return reply;
        }
        catch (NotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
    }
}
