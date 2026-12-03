using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Common;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Users;

public record UserDto(
    Guid Id, string Email, string Role, bool IsDisabled, bool IsLockedOut,
    DateTime CreatedAtUtc, DateTime? LastLoginAtUtc, int ActiveSessions, bool MfaEnabled);

public record ChangeRoleRequest(string Role);

public record SecurityEventDto(
    long Id, string Type, string? Email, string? Actor, string? IpAddress, string? Details, DateTime CreatedAtUtc);

/// <summary>Admin-only user management and the security log.</summary>
public class UserAdminService(IAppDbContext db, ICurrentUser caller, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<UserDto>> ListAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var now = Now;

        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u => u.Email.Contains(search.Trim().ToLower()));

        var total = await query.CountAsync(ct);
        var users = await query
            .OrderBy(u => u.Role == Roles.User).ThenBy(u => u.Email) // staff first
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserDto(
                u.Id, u.Email, u.Role, u.IsDisabled,
                u.LockedUntilUtc != null && u.LockedUntilUtc > now,
                u.CreatedAtUtc, u.LastLoginAtUtc,
                db.RefreshTokens.Count(t => t.UserId == u.Id && t.RevokedAtUtc == null && t.ExpiresAtUtc > now),
                u.MfaEnabled))
            .ToListAsync(ct);

        return new PagedResult<UserDto>(users, page, pageSize, total);
    }

    public async Task<UserDto> ChangeRoleAsync(Guid id, string role, CancellationToken ct)
    {
        var user = await LoadOtherUserAsync(id, "change your own role", ct);
        if (!Roles.IsValid(role)) throw new DomainException($"Unknown role '{role}'.");
        if (user.Role == role) return await GetAsync(id, ct);

        var old = user.Role;
        user.ChangeRole(role);

        // Make the change take effect now instead of when their refresh token expires.
        await AuthService.RevokeAllForUserAsync(db, id, "role changed", Now, ct);
        Log(SecurityEventType.RoleChanged, user, $"{old} -> {role}");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<UserDto> DisableAsync(Guid id, CancellationToken ct)
    {
        var user = await LoadOtherUserAsync(id, "disable your own account", ct);
        user.Disable();
        await AuthService.RevokeAllForUserAsync(db, id, "account disabled", Now, ct);
        Log(SecurityEventType.UserDisabled, user, null);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<UserDto> EnableAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([id], ct) ?? throw new NotFoundException("User", id);
        user.Enable();
        Log(SecurityEventType.UserEnabled, user, null);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// For a user who lost their phone and their recovery codes. They sign in with just
    /// the password afterwards and can set 2FA up again. Sessions are revoked in case
    /// the "lost" phone is actually in someone else's hands.
    /// </summary>
    public async Task<UserDto> ResetMfaAsync(Guid id, CancellationToken ct)
    {
        var user = await LoadOtherUserAsync(id, "reset your own two-factor authentication", ct);
        user.DisableMfa();
        await Auth.MfaService.RemoveRecoveryCodesAsync(db, id, ct);
        await AuthService.RevokeAllForUserAsync(db, id, "2FA reset by admin", Now, ct);
        Log(SecurityEventType.MfaReset, user, null);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<SecurityEventDto>> SecurityEventsAsync(string? type, string? email, int take, CancellationToken ct)
    {
        var query = db.SecurityEvents.AsNoTracking();
        if (Enum.TryParse<SecurityEventType>(type, ignoreCase: true, out var t)) query = query.Where(e => e.Type == t);
        if (!string.IsNullOrWhiteSpace(email)) query = query.Where(e => e.Email != null && e.Email.Contains(email.Trim().ToLower()));

        return await query.OrderByDescending(e => e.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(e => new SecurityEventDto(e.Id, e.Type.ToString(), e.Email, e.Actor, e.IpAddress, e.Details, e.CreatedAtUtc))
            .ToListAsync(ct);
    }

    private async Task<UserDto> GetAsync(Guid id, CancellationToken ct)
    {
        var now = Now;
        return await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => new UserDto(u.Id, u.Email, u.Role, u.IsDisabled,
                u.LockedUntilUtc != null && u.LockedUntilUtc > now, u.CreatedAtUtc, u.LastLoginAtUtc,
                db.RefreshTokens.Count(t => t.UserId == u.Id && t.RevokedAtUtc == null && t.ExpiresAtUtc > now),
                u.MfaEnabled))
            .FirstAsync(ct);
    }

    /// <summary>
    /// Admins can't demote or disable themselves - otherwise the last admin could lock
    /// everyone out of user management by accident.
    /// </summary>
    private async Task<AppUser> LoadOtherUserAsync(Guid id, string action, CancellationToken ct)
    {
        if (caller.UserId == id) throw new DomainException($"You can't {action}. Ask another administrator.");
        return await db.Users.FindAsync([id], ct) ?? throw new NotFoundException("User", id);
    }

    private void Log(SecurityEventType type, AppUser user, string? details) =>
        db.SecurityEvents.Add(new SecurityEvent(type, user.Id, user.Email, caller.Name, caller.IpAddress, details, Now));
}
