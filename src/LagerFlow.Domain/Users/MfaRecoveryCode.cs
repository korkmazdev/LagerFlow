namespace LagerFlow.Domain.Users;

/// <summary>
/// One-time backup code for when the authenticator app is gone (lost phone).
/// Stored as a SHA-256 hash, like refresh tokens - the user sees the plain codes exactly once.
/// </summary>
public class MfaRecoveryCode
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public string CodeHash { get; private set; } = null!;
    public DateTime? UsedAtUtc { get; private set; }

    private MfaRecoveryCode() { } // EF

    public MfaRecoveryCode(Guid userId, string codeHash)
    {
        UserId = userId;
        CodeHash = codeHash;
    }

    public bool IsUsed => UsedAtUtc is not null;

    public void MarkUsed(DateTime nowUtc) => UsedAtUtc = nowUtc;
}
