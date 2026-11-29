using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ElectroShop.AuthService.Data;
using ElectroShop.AuthService.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace ElectroShop.AuthService.Services;

public interface IJwtTokenService
{
    Task<string> GenerateAccessTokenAsync(ApplicationUser user);

    Task<RefreshToken> GenerateRefreshTokenAsync(ApplicationUser user, CancellationToken ct = default);

    /// <summary>Rotation: старий токен відкликається, замість нього видається новий.</summary>
    Task<(string AccessToken, RefreshToken RefreshToken)?> RefreshAsync(string refreshToken, CancellationToken ct = default);

    Task RevokeAsync(string refreshToken, CancellationToken ct = default);

    Task RevokeAllAsync(string userId, CancellationToken ct = default);
}

public sealed class JwtTokenService : IJwtTokenService
{
    /// <summary>Access token короткоживучий: якщо його вкрадуть, вікно зловживання мале.</summary>
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Refresh token довгий, але зберігається в БД і може бути відкликаний.</summary>
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<JwtTokenService> _logger;

    public JwtTokenService(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger<JwtTokenService> logger)
    {
        _userManager = userManager;
        _context = context;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string> GenerateAccessTokenAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new("username", user.UserName ?? ""),
            new("userId", user.Id)
        };

        // Ролі в токені дозволяють авторизацію БЕЗ звернення до Auth Service.
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"] ?? "electroshop-auth",
            audience: _configuration["Jwt:Audience"] ?? "electroshop-api",
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.Add(AccessTokenLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<RefreshToken> GenerateRefreshTokenAsync(ApplicationUser user, CancellationToken ct = default)
    {
        var token = new RefreshToken
        {
            UserId = user.Id,
            Token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            ExpiresAt = DateTime.UtcNow.Add(RefreshTokenLifetime)
        };

        _context.RefreshTokens.Add(token);
        await _context.SaveChangesAsync(ct);

        return token;
    }

    public async Task<(string AccessToken, RefreshToken RefreshToken)?> RefreshAsync(
        string refreshToken, CancellationToken ct = default)
    {
        var stored = await _context.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.Token == refreshToken, ct);

        if (stored is null || !stored.IsActive || stored.User is null)
        {
            _logger.LogWarning("Спроба оновлення за недійсним refresh token");
            return null;
        }

        // ROTATION: старий токен відкликається одразу — якщо його хтось
        // перехопив і спробує використати повторно, спроба провалиться.
        var fresh = await GenerateRefreshTokenAsync(stored.User, ct);

        stored.RevokedAt = DateTime.UtcNow;
        stored.ReplacedByToken = fresh.Token;
        await _context.SaveChangesAsync(ct);

        var accessToken = await GenerateAccessTokenAsync(stored.User);

        return (accessToken, fresh);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await _context.RefreshTokens.FirstOrDefaultAsync(t => t.Token == refreshToken, ct);
        if (stored is null || !stored.IsActive) return;

        stored.RevokedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);
    }

    /// <summary>Відкликає всі токени користувача — після скидання пароля.</summary>
    public async Task RevokeAllAsync(string userId, CancellationToken ct = default)
    {
        var tokens = await _context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in tokens)
            token.RevokedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(ct);
    }

    private string SigningKey => _configuration["Jwt:SecretKey"]
        ?? throw new InvalidOperationException("Не задано Jwt:SecretKey (user-secrets або змінна оточення).");
}
