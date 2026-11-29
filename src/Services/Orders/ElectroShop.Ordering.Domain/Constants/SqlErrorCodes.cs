namespace ElectroShop.Ordering.Domain.Constants;

/// <summary>
/// Номери помилок, якими процедури з Лаб. 01 сигналізують про бізнес-ситуації,
/// та стандартні коди SQL Server. Використовуються транслятором SqlException → доменний виняток.
/// </summary>
public static class SqlErrorCodes
{
    // --- порушення унікальності (SQL Server) ---
    public const int DuplicateKey = 2601;
    public const int UniqueConstraintViolation = 2627;

    // --- «не знайдено» (ord.usp_*) ---
    public const int CustomerNotFound = 51010;
    public const int OrderCreateCustomerNotFound = 51020;
    public const int OrderNotFound = 51030;
    public const int PromotionOrderNotFound = 51040;

    // --- бізнес-конфлікти (ord.usp_*) ---
    public const int CustomerHasActiveOrders = 51011;
    public const int EmptyOrder = 51021;
    public const int NonPositiveQuantity = 51022;
    public const int ProductNotInReplica = 51023;
    public const int ConcurrencyConflict = 51031;
    public const int UnknownStatus = 51032;
    public const int InvalidStatusTransition = 51033;
    public const int ShippingUnpaidOrder = 51034;
    public const int PromotionOnPaidOrder = 51041;
    public const int PromotionNotFound = 51042;
    public const int PromotionAlreadyApplied = 51043;
}
