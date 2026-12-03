using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Auth;

public record RegisterRequest(string Email, string Password);
public record LoginRequest(string Email, string Password);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>What the client gets in the response body. The refresh token is NOT in here - it goes in an httpOnly cookie.</summary>
public record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, string Email, string Role, IReadOnlyList<string> Permissions);

/// <summary>Result of a successful sign-in / refresh: the body plus the refresh token for the cookie.</summary>
public record AuthResult(AuthResponse Response, string RefreshToken, DateTime RefreshExpiresAtUtc);

public record MeResponse(
    Guid Id, string Email, string Role, IReadOnlyList<string> Permissions, DateTime CreatedAtUtc, int ActiveSessions,
    bool MfaEnabled, int RecoveryCodesLeft);

/// <summary>Either a finished sign-in, or (2FA on) a challenge the client has to answer with a code.</summary>
public record LoginResult(AuthResult? Session, string? MfaChallenge);

public record MfaVerifyRequest(string ChallengeToken, string Code);

public class MfaVerifyValidator : AbstractValidator<MfaVerifyRequest>
{
    public MfaVerifyValidator()
    {
        RuleFor(x => x.ChallengeToken).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20); // 6 digits, or a recovery code like ABCDE-FGHJK
    }
}

public class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        // Length over complexity rules (in line with NIST 800-63B).
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
    }
}

public class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(12).MaximumLength(128)
            .NotEqual(x => x.CurrentPassword).WithMessage("The new password must be different from the current one.");
    }
}

public class AuthService(
    IAppDbContext db, IPasswordHasher hasher, ITokenService tokens, ISecretProtector secrets,
    ICurrentUser caller, TimeProvider clock)
{
    // Same message for "no such user" and "wrong password" so the endpoint
    // can't be used to find out which emails are registered.
    private const string InvalidCredentials = "Invalid email or password.";
    private const string SessionExpired = "Your session has expired. Please sign in again.";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AuthResult> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new AuthException("Could not register with these details.");

        // Self-registration always gives the User role. Other roles are given by an admin.
        var user = new AppUser(email, hasher.Hash(req.Password), Roles.User);
        user.RegisterSuccessfulLogin(Now);
        db.Users.Add(user);
        Log(SecurityEventType.Registered, user);

        return await IssueAsync(user, familyId: Guid.NewGuid(), ct);
    }

    public async Task<LoginResult> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            // Hash anyway so a missing user takes roughly as long as a wrong password (timing).
            hasher.Hash(req.Password);
            Log(SecurityEventType.LoginFailed, null, email, "unknown email");
            await db.SaveChangesAsync(ct);
            throw new AuthException(InvalidCredentials);
        }

        if (!user.CanSignIn(Now))
        {
            Log(SecurityEventType.LoginBlocked, user, details: user.IsDisabled ? "disabled" : "locked out");
            await db.SaveChangesAsync(ct);
            throw new AuthException(user.IsDisabled
                ? "This account has been disabled. Contact an administrator."
                : "Account is temporarily locked. Try again later.");
        }

        if (!hasher.Verify(user.PasswordHash, req.Password, out var needsRehash))
        {
            var lockedNow = user.RegisterFailedLogin(Now);
            Log(SecurityEventType.LoginFailed, user, details: "wrong password");
            if (lockedNow) Log(SecurityEventType.AccountLockedOut, user, details: $"{AppUser.MaxFailedLogins} failed attempts");
            await db.SaveChangesAsync(ct);
            throw new AuthException(InvalidCredentials);
        }

        if (needsRehash) user.UpdatePasswordHash(hasher.Hash(req.Password));

        if (user.MfaEnabled)
        {
            // Password is right, but no session yet. The failed-login counter is NOT reset
            // here - otherwise an attacker with the password could guess codes forever by
            // logging in again after every 4 wrong ones.
            await db.SaveChangesAsync(ct);
            return new LoginResult(null, tokens.CreateMfaChallenge(user));
        }

        user.RegisterSuccessfulLogin(Now);
        Log(SecurityEventType.LoginSucceeded, user);
        return new LoginResult(await IssueAsync(user, familyId: Guid.NewGuid(), ct), null);
    }

    /// <summary>Second login step: the challenge from <see cref="LoginAsync"/> plus a TOTP or recovery code.</summary>
    public async Task<AuthResult> VerifyMfaAsync(MfaVerifyRequest req, CancellationToken ct)
    {
        var userId = await tokens.ReadMfaChallengeAsync(req.ChallengeToken)
                     ?? throw new AuthException("The sign-in took too long. Please start again.");
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);

        if (!user.CanSignIn(Now) || !user.MfaEnabled)
            throw new AuthException("Account is temporarily locked. Try again later.");

        var method = await CheckSecondFactorAsync(user, req.Code, ct);
        if (method is null)
        {
            // wrong codes count towards the same lockout as wrong passwords
            var lockedNow = user.RegisterFailedLogin(Now);
            Log(SecurityEventType.MfaFailed, user);
            if (lockedNow) Log(SecurityEventType.AccountLockedOut, user, details: "too many wrong 2FA codes");
            await db.SaveChangesAsync(ct);
            throw new AuthException("The code is not valid.");
        }

        user.RegisterSuccessfulLogin(Now);
        Log(SecurityEventType.LoginSucceeded, user, details: method);
        return await IssueAsync(user, familyId: Guid.NewGuid(), ct);
    }

    /// <returns>"totp" / "recovery code", or null if the code is wrong (or replayed).</returns>
    private async Task<string?> CheckSecondFactorAsync(AppUser user, string code, CancellationToken ct)
    {
        var step = Totp.Verify(secrets.Unprotect(user.TotpSecretEncrypted!), code, Now);
        if (step is not null) return user.TryUseTotpStep(step.Value) ? "totp" : null;

        var hash = Hash(MfaService.NormalizeRecoveryCode(code));
        var recovery = await db.MfaRecoveryCodes
            .FirstOrDefaultAsync(c => c.UserId == user.Id && c.CodeHash == hash && c.UsedAtUtc == null, ct);
        if (recovery is null) return null;

        recovery.MarkUsed(Now);
        Log(SecurityEventType.RecoveryCodeUsed, user);
        return "recovery code";
    }

    /// <summary>
    /// Swap a refresh token for a new access token + a new refresh token (rotation).
    /// </summary>
    public async Task<AuthResult> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) throw new AuthException(SessionExpired);

        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) throw new AuthException(SessionExpired);

        var user = await db.Users.FirstAsync(u => u.Id == stored.UserId, ct);

        if (stored.WasReplaced)
        {
            // This token was already exchanged once. The legitimate client has the
            // newer one, so whoever sends this old one has a copy they shouldn't.
            // Kill the whole session family - both parties have to sign in again.
            await RevokeFamilyAsync(stored.FamilyId, "reuse detected", ct);
            Log(SecurityEventType.RefreshTokenReuse, user, details: $"family {stored.FamilyId}");
            await db.SaveChangesAsync(ct);
            throw new AuthException(SessionExpired);
        }

        if (!stored.IsActive(Now) || !user.CanSignIn(Now))
            throw new AuthException(SessionExpired);

        // Role / disabled state is re-read from the database here, so a role change
        // or a disabled account takes effect at the latest when the access token expires.
        var result = await IssueAsync(user, stored.FamilyId, ct, rotateFrom: stored);
        return result;
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return;

        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) return;

        // revoke the whole family, so an older rotated copy can't be used either
        await RevokeFamilyAsync(stored.FamilyId, "logout", ct);
        Log(SecurityEventType.LoggedOut, await db.Users.FindAsync([stored.UserId], ct));
        await db.SaveChangesAsync(ct);
    }

    public async Task LogoutEverywhereAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct) ?? throw new AuthException(SessionExpired);
        await RevokeAllForUserAsync(db, userId, "logout everywhere", Now, ct);
        Log(SecurityEventType.LoggedOutEverywhere, user);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Changes the password and signs out every other session. Returns a fresh session for this device.</summary>
    public async Task<AuthResult> ChangePasswordAsync(Guid userId, ChangePasswordRequest req, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct) ?? throw new AuthException(SessionExpired);

        if (!hasher.Verify(user.PasswordHash, req.CurrentPassword, out _))
            throw new AuthException("The current password is not correct.");

        user.UpdatePasswordHash(hasher.Hash(req.NewPassword));
        await RevokeAllForUserAsync(db, userId, "password changed", Now, ct);
        Log(SecurityEventType.PasswordChanged, user);

        return await IssueAsync(user, Guid.NewGuid(), ct);
    }

    public async Task<MeResponse> MeAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new AuthException(SessionExpired);
        var now = Now;
        var sessions = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null && t.ExpiresAtUtc > now)
            .CountAsync(ct);
        var codesLeft = await db.MfaRecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAtUtc == null, ct);
        return new MeResponse(user.Id, user.Email, user.Role, Permissions.ForRole(user.Role), user.CreatedAtUtc, sessions,
            user.MfaEnabled, codesLeft);
    }

    // ---------------------------------------------------------------------

    private async Task<AuthResult> IssueAsync(AppUser user, Guid familyId, CancellationToken ct, RefreshToken? rotateFrom = null)
    {
        var (access, accessExpires) = tokens.CreateAccessToken(user);

        // 256 bits from a CSPRNG. Only the hash goes into the database.
        var refresh = Base64Url(RandomNumberGenerator.GetBytes(32));
        var entity = new RefreshToken(user.Id, Hash(refresh), familyId, Now, tokens.RefreshTokenLifetime,
            caller.IpAddress, caller.UserAgent);
        db.RefreshTokens.Add(entity);

        rotateFrom?.Revoke(Now, "rotated", replacedBy: entity.Id);

        await db.SaveChangesAsync(ct);

        var response = new AuthResponse(access, accessExpires, user.Email, user.Role, Permissions.ForRole(user.Role));
        return new AuthResult(response, refresh, entity.ExpiresAtUtc);
    }

    private async Task RevokeFamilyAsync(Guid familyId, string reason, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in active) t.Revoke(Now, reason);
    }

    internal static async Task RevokeAllForUserAsync(IAppDbContext db, Guid userId, string reason, DateTime now, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in active) t.Revoke(now, reason);
    }

    internal void Log(SecurityEventType type, AppUser? user, string? email = null, string? details = null) =>
        db.SecurityEvents.Add(new SecurityEvent(type, user?.Id, user?.Email ?? email, actor: null,
            caller.IpAddress, details, Now));

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public class AuthException(string message) : Exception(message);
