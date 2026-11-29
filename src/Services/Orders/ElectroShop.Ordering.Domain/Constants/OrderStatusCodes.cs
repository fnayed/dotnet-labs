namespace ElectroShop.Ordering.Domain.Constants;

/// <summary>Текстові коди статусів — саме їх приймає процедура ord.usp_Order_ChangeStatus.</summary>
public static class OrderStatusCodes
{
    public const string Submitted = "Submitted";
    public const string AwaitingValidation = "AwaitingValidation";
    public const string StockConfirmed = "StockConfirmed";
    public const string Paid = "Paid";
    public const string Shipped = "Shipped";
    public const string Cancelled = "Cancelled";
}
