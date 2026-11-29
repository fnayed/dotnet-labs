using System.Security.Claims;
using ElectroShop.AuthService.Data;
using ElectroShop.AuthService.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.AuthService.Controllers;

/// <summary>
/// Керування користувачами.
///
/// Admin-endpoints позначені [Authorize(Roles = "Admin")];
/// owner-endpoints перевіряють, що userId з токена збігається з {id},
/// або користувач має роль Admin.
/// </summary>
[ApiController]
[Route("users")]
[Authorize]
[Produces("application/json")]
public class UsersController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _context;

    public UsersController(UserManager<ApplicationUser> userManager, ApplicationDbContext context)
    {
        _userManager = userManager;
        _context = context;
    }

    /// <summary>Список користувачів — лише Admin.</summary>
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var users = await _userManager.Users
            .Select(u => new { u.Id, u.UserName, u.Email, u.FullName, u.EmailConfirmed, u.CreatedAt, u.LastLoginAt })
            .ToListAsync(ct);

        return Ok(users);
    }

    /// <summary>Дані користувача — власник або Admin.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();

        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        return Ok(new
        {
            user.Id,
            user.UserName,
            user.Email,
            user.FullName,
            user.EmailConfirmed,
            roles = await _userManager.GetRolesAsync(user)
        });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateProfileRequest request)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();

        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        user.FullName = request.FullName;
        var result = await _userManager.UpdateAsync(user);

        return result.Succeeded ? NoContent() : BadRequest(result.Errors);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var result = await _userManager.DeleteAsync(user);
        return result.Succeeded ? NoContent() : BadRequest(result.Errors);
    }

    /// <summary>Історія refresh tokens — власник або Admin.</summary>
    [HttpGet("{id}/tokens")]
    public async Task<IActionResult> GetTokens(string id, CancellationToken ct)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();

        var tokens = await _context.RefreshTokens
            .Where(t => t.UserId == id)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.CreatedAt, t.ExpiresAt, t.RevokedAt, active = t.RevokedAt == null && t.ExpiresAt > DateTime.UtcNow })
            .ToListAsync(ct);

        return Ok(tokens);
    }

    [HttpGet("{id}/roles")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GetRoles(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(await _userManager.GetRolesAsync(user));
    }

    [HttpPost("{id}/roles")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AddRole(string id, [FromBody] RoleRequest request)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var result = await _userManager.AddToRoleAsync(user, request.Role);
        return result.Succeeded ? NoContent() : BadRequest(result.Errors);
    }

    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoveRole(string id, string role)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var result = await _userManager.RemoveFromRoleAsync(user, role);
        return result.Succeeded ? NoContent() : BadRequest(result.Errors);
    }

    private bool IsOwnerOrAdmin(string userId) =>
        User.FindFirstValue("userId") == userId || User.IsInRole(Roles.Admin);
}

public record UpdateProfileRequest(string? FullName);

public record RoleRequest(string Role);
