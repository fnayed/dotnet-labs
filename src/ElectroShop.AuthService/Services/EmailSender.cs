namespace ElectroShop.AuthService.Services;

public interface IEmailSender
{
    Task SendEmailConfirmationAsync(string email, string token, CancellationToken ct = default);

    Task SendPasswordResetAsync(string email, string token, CancellationToken ct = default);
}

/// <summary>
/// Mock-відправник для розробки: лист не надсилається, а пишеться в лог —
/// токен можна скопіювати з Dashboard. У production тут був би SMTP або
/// зовнішній сервіс розсилки.
/// </summary>
public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger) => _logger = logger;

    public Task SendEmailConfirmationAsync(string email, string token, CancellationToken ct = default)
    {
        _logger.LogInformation("[MOCK EMAIL] Підтвердження {Email}: токен {Token}", email, token);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken ct = default)
    {
        _logger.LogInformation("[MOCK EMAIL] Скидання пароля {Email}: токен {Token}", email, token);
        return Task.CompletedTask;
    }
}
