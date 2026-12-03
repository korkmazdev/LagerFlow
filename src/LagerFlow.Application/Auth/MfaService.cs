using System.Security.Cryptography;
using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Auth;

public record MfaSetupResponse(string Secret, string OtpAuthUri);
public record MfaCodeRequest(string Code);
public record MfaDisableRequest(string Password);
public record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>
/// Turning two-factor authentication on and off for the signed-in user.
/// Setup is two steps on purpose: the secret only becomes active after the user has typed a
/// code from their app, so a half-finished setup can never lock them out.
/// </summary>
public class MfaService(
    IAppDbContext db, IPasswordHasher hasher, ISecretProtector secrets, ICurrentUser caller, TimeProvider clock)
{
    private const string Issuer = "LagerFlow"; // the name shown in the authenticator app
    private const int RecoveryCodeCount = 10;
    // no 0/O, 1/I/L - these get read off paper and typed in by hand
    private const string RecoveryAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<MfaSetupResponse> BeginSetupAsync(Guid userId, CancellationToken ct)
    {
        var user = await LoadAsync(userId, ct);
        var secret = Totp.GenerateSecret();
        user.BeginMfaSetup(secrets.Protect(secret));
        await db.SaveChangesAsync(ct);
        return new MfaSetupResponse(secret, Totp.ProvisioningUri(Issuer, user.Email, secret));
    }

    public async Task<RecoveryCodesResponse> ConfirmSetupAsync(Guid userId, MfaCodeRequest req, CancellationToken ct)
    {
        var user = await LoadAsync(userId, ct);
        if (user.PendingTotpSecretEncrypted is null) throw new DomainException("Start the two-factor setup first.");

        var step = Totp.Verify(secrets.Unprotect(user.PendingTotpSecretEncrypted), req.Code, Now)
                   ?? throw new DomainException("The code is not valid. Check that the time on your phone is correct.");

        user.ConfirmMfaSetup(step);
        var codes = await ReplaceRecoveryCodesAsync(user.Id, ct);
        Log(SecurityEventType.MfaEnabled, user);
        await db.SaveChangesAsync(ct);
        return new RecoveryCodesResponse(codes);
    }

    /// <summary>Re-confirming the password, so a session left open on a shared PC can't switch 2FA off.</summary>
    public async Task DisableAsync(Guid userId, MfaDisableRequest req, CancellationToken ct)
    {
        var user = await LoadAsync(userId, ct);
        if (!hasher.Verify(user.PasswordHash, req.Password, out _))
            throw new AuthException("The password is not correct.");

        user.DisableMfa();
        await RemoveRecoveryCodesAsync(db, userId, ct);
        Log(SecurityEventType.MfaDisabled, user);
        await db.SaveChangesAsync(ct);
    }

    public async Task<RecoveryCodesResponse> RegenerateRecoveryCodesAsync(Guid userId, MfaDisableRequest req, CancellationToken ct)
    {
        var user = await LoadAsync(userId, ct);
        if (!user.MfaEnabled) throw new DomainException("Two-factor authentication is not enabled.");
        if (!hasher.Verify(user.PasswordHash, req.Password, out _))
            throw new AuthException("The password is not correct.");

        var codes = await ReplaceRecoveryCodesAsync(user.Id, ct);
        await db.SaveChangesAsync(ct);
        return new RecoveryCodesResponse(codes);
    }

    internal static string NormalizeRecoveryCode(string code) =>
        code.Replace("-", "").Replace(" ", "").ToUpperInvariant();

    // Loaded + removed through the change tracker (not ExecuteDelete) so the delete and
    // the new codes are saved in the same transaction as the rest of the change.
    internal static async Task RemoveRecoveryCodesAsync(IAppDbContext db, Guid userId, CancellationToken ct) =>
        db.MfaRecoveryCodes.RemoveRange(await db.MfaRecoveryCodes.Where(c => c.UserId == userId).ToListAsync(ct));

    private async Task<List<string>> ReplaceRecoveryCodesAsync(Guid userId, CancellationToken ct)
    {
        await RemoveRecoveryCodesAsync(db, userId, ct);

        var codes = new List<string>(RecoveryCodeCount);
        for (var i = 0; i < RecoveryCodeCount; i++)
        {
            // 10 chars from 31 symbols ~ 50 bits each: plenty for a one-time code behind a lockout
            var raw = RandomNumberGenerator.GetString(RecoveryAlphabet, 10);
            codes.Add($"{raw[..5]}-{raw[5..]}");
            db.MfaRecoveryCodes.Add(new MfaRecoveryCode(userId, AuthService.Hash(raw)));
        }
        return codes;
    }

    private async Task<AppUser> LoadAsync(Guid userId, CancellationToken ct) =>
        await db.Users.FindAsync([userId], ct) ?? throw new AuthException("Your session has expired. Please sign in again.");

    private void Log(SecurityEventType type, AppUser user) =>
        db.SecurityEvents.Add(new SecurityEvent(type, user.Id, user.Email, actor: null, caller.IpAddress, null, Now));
}
