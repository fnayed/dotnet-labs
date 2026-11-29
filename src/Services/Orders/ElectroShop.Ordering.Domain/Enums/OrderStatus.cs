namespace ElectroShop.Ordering.Domain.Enums;

/// <summary>Статуси замовлення з довідника ord.OrderStatuses (Лаб. 01).</summary>
public enum OrderStatus : byte
{
    Submitted = 1,
    AwaitingValidation = 2,
    StockConfirmed = 3,
    Paid = 4,
    Shipped = 5,
    Cancelled = 6
}
