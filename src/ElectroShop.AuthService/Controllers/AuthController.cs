using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;
using ElectroShop.AuthService.Models;
using ElectroShop.AuthService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.AuthService.Controllers;

/// <summary>
/// Автентифікація: реєстрація, вхід, оновлення токенів, підтвердження email і
/// відновлення пароля.
///
/// Access token повертається в тілі відповіді, refresh token — у HttpOnly
/// cookie: JavaScript його не бачить, тому XSS не може його викрасти.
/// </summary>
[ApiController]
[Route("auth")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private const string RefreshCookieName = "refresh_token";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IJwtTokenService _tokens;
    private readonly IEmailSender _email;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtTokenService tokens,
        IEmailSender email,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _tokens = tokens;
        _email = email;
        _logger = logger;
    }

    /// <summary>Реєстрація: роль User призначається автоматично, email треба підтвердити.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        var user = new ApplicationUser
        {
            UserName = request.Username,
            Email = request.Email,
            FullName = request.FullName
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return ValidationProblem(ToModelState(result));

        await _userManager.AddToRoleAsync(user, Roles.User);

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        await _email.SendEmailConfirmationAsync(user.Email!, token, ct);

        _logger.LogInformation("Зареєстровано користувача {UserId}", user.Id);

        return CreatedAtAction(nameof(Register), new { id = user.Id },
            new { user.Id, user.UserName, message = "Підтвердьте email за посиланням у листі." });
    }

    /// <summary>Вхід. Для непідтверджених email вхід заблоковано.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByNameAsync(request.Username)
                   ?? await _userManager.FindByEmailAsync(request.Username);

        if (user is null)
            return Unauthorized(new { message = "Невірні облікові дані." });

        if (!user.EmailConfirmed)
            return Unauthorized(new { message = "Email не підтверджено." });

        var signIn = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

        if (signIn.IsLockedOut)
            return Unauthorized(new { message = "Обліковий запис тимчасово заблоковано." });

        if (!signIn.Succeeded)
            return Unauthorized(new { message = "Невірні облікові дані." });

        user.LastLoginAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        var accessToken = await _tokens.GenerateAccessTokenAsync(user);
        var refreshToken = await _tokens.GenerateRefreshTokenAsync(user, ct);

        SetRefreshCookie(refreshToken);

        return Ok(new TokenResponse(accessToken,
            (int)JwtTokenService.AccessTokenLifetime.TotalSeconds,
            await _userManager.GetRolesAsync(user)));
    }

    /// <summary>Новий access token за refresh token із cookie (з rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
            return Unauthorized(new { message = "Refresh token відсутній." });

        var result = await _tokens.RefreshAsync(refreshToken, ct);
        if (result is null)
            return Unauthorized(new { message = "Refresh token недійсний або відкликаний." });

        SetRefreshCookie(result.Value.RefreshToken);

        return Ok(new TokenResponse(result.Value.AccessToken,
            (int)JwtTokenService.AccessTokenLifetime.TotalSeconds, []));
    }

    [HttpPost("revoke")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(CancellationToken ct)
    {
        if (Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
            await _tokens.RevokeAsync(refreshToken, ct);

        Response.Cookies.Delete(RefreshCookieName);
        return NoContent();
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct) => await Revoke(ct);

    /// <summary>Підтвердження email одноразовим токеном із листа.</summary>
    [HttpGet("confirm-email")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmEmail([FromQuery] string userId, [FromQuery] string token)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null) return NotFound(new { message = "Користувача не знайдено." });

        var result = await _userManager.ConfirmEmailAsync(user, token);

        return result.Succeeded
            ? Ok(new { message = "Email підтверджено." })
            : BadRequest(new { message = "Токен недійсний або прострочений." });
    }

    [HttpPost("resend-confirmation")]
    [AllowAnonymous]
    public async Task<IActionResult> ResendConfirmation([FromBody] EmailRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);

        // Не розкриваємо, чи існує такий email.
        if (user is not null && !user.EmailConfirmed)
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            await _email.SendEmailConfirmationAsync(user.Email!, token, ct);
        }

        return Ok(new { message = "Якщо адреса існує, лист надіслано." });
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] EmailRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);

        if (user is not null)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            await _email.SendPasswordResetAsync(user.Email!, token, ct);
        }

        return Ok(new { message = "Якщо адреса існує, лист надіслано." });
    }

    /// <summary>Скидання пароля; після успіху всі refresh tokens відкликаються.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user is null) return BadRequest(new { message = "Токен недійсний." });

        var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
            return ValidationProblem(ToModelState(result));

        await _tokens.RevokeAllAsync(user.Id, ct);

        return Ok(new { message = "Пароль змінено, всі сесії завершено." });
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            return ValidationProblem(ToModelState(result));

        await _tokens.RevokeAllAsync(user.Id, ct);

        return Ok(new { message = "Пароль змінено." });
    }

    /// <summary>
    /// HttpOnly — недоступний для JavaScript (захист від XSS);
    /// Secure — лише по HTTPS; SameSite=Strict — захист від CSRF.
    /// </summary>
    private void SetRefreshCookie(RefreshToken token) =>
        Response.Cookies.Append(RefreshCookieName, token.Token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Expires = token.ExpiresAt,
            Path = "/auth"
        });

    private static ModelStateDictionary ToModelState(IdentityResult result)
    {
        var state = new ModelStateDictionary();
        foreach (var error in result.Errors)
            state.AddModelError(error.Code, error.Description);

        return state;
    }
}

public record RegisterRequest(
    [Required, StringLength(64, MinimumLength = 3)] string Username,
    [Required, EmailAddress] string Email,
    [Required, StringLength(100, MinimumLength = 8)] string Password,
    string? FullName);

public record LoginRequest(
    [Required] string Username,
    [Required] string Password);

public record EmailRequest([Required, EmailAddress] string Email);

public record ResetPasswordRequest(
    [Required, EmailAddress] string Email,
    [Required] string Token,
    [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

public record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

public record TokenResponse(string AccessToken, int ExpiresInSeconds, IEnumerable<string> Roles);

public static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
}
