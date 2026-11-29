using ElectroShop.Ordering.Domain.Constants;
using ElectroShop.Ordering.Domain.Exceptions;
using Microsoft.Data.SqlClient;

namespace ElectroShop.Ordering.Dal.Infrastructure;

/// <summary>
/// Перетворює SqlException на доменні винятки: «сирий» текст помилки SQL Server
/// ніколи не доходить до API. Номери 51xxx кидають процедури з Лаб. 01.
/// </summary>
public static class SqlExceptionTranslator
{
    public static DomainException Translate(SqlException ex) => ex.Number switch
    {
        SqlErrorCodes.CustomerNotFound
            or SqlErrorCodes.OrderCreateCustomerNotFound
            or SqlErrorCodes.OrderNotFound
            or SqlErrorCodes.PromotionOrderNotFound
            => new NotFoundException(CleanMessage(ex), ex),

        SqlErrorCodes.DuplicateKey or SqlErrorCodes.UniqueConstraintViolation
            => new BusinessConflictException("Запис із такими унікальними значеннями вже існує.", ex.Number, ex),

        SqlErrorCodes.EmptyOrder
            or SqlErrorCodes.NonPositiveQuantity
            => new DomainValidationException(CleanMessage(ex)),

        _ when ex.Number is >= 51000 and < 52000
            => new BusinessConflictException(CleanMessage(ex), ex.Number, ex),

        _ => new BusinessConflictException("Помилка збереження даних.", ex.Number, ex)
    };

    /// <summary>true для помилок, які мають стати доменними (решта — інфраструктурні, 500).</summary>
    public static bool IsDomainError(SqlException ex) =>
        ex.Number is >= 51000 and < 52000
        || ex.Number is SqlErrorCodes.DuplicateKey or SqlErrorCodes.UniqueConstraintViolation;

    private static string CleanMessage(SqlException ex)
    {
        // Повідомлення процедур написані для користувача; службовий префікс прибираємо.
        var message = ex.Message;
        var idx = message.IndexOf("\r\n", StringComparison.Ordinal);
        return idx > 0 ? message[..idx] : message;
    }
}
