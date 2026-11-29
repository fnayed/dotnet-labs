using Microsoft.AspNetCore.Identity;

namespace ElectroShop.AuthService.Models;

/// <summary>Користувач Identity з додатковими полями домену.</summary>
public class ApplicationUser : IdentityUser
{
    public string? FullName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

/// <summary>
/// Refresh token зберігається в БД з датами створення, закінчення і
/// відкликання — це дає змогу реалізувати rotation і примусовий вихід.
/// </summary>
public class RefreshToken
{
    public long Id { get; set; }
    public string UserId { get; set; } = "";
    public string Token { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByToken { get; set; }

    public bool IsActive => RevokedAt is null && DateTime.UtcNow < ExpiresAt;

    public ApplicationUser? User { get; set; }
}
