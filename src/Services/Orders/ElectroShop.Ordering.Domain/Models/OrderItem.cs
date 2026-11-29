namespace ElectroShop.Ordering.Domain.Models;

/// <summary>
/// Позиція замовлення — таблиця ord.OrderItems.
/// ProductId — посилання на БД Каталогу БЕЗ FK, а ProductName і UnitPrice —
/// знімок на момент замовлення (політика дублювання з Лаб. 01).
/// </summary>
public class OrderItem
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long ProductId { get; set; }
    public string ProductName { get; set; } = "";   // знімок на момент замовлення
    public decimal UnitPrice { get; set; }          // знімок на момент замовлення
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}
