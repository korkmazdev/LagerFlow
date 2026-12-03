namespace LagerFlow.Domain.Users;

/// <summary>
/// A long-lived token used to get new short-lived access tokens.
///
/// - Only a SHA-256 hash of the token is stored. A database leak doesn't give
///   anyone working tokens.
/// - Rotation: every refresh replaces the token with a new one in the same family.
/// - Reuse detection: if a token that was already replaced is used again, someone
///   has a stolen copy, so the whole family (that login session) is revoked.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = null!;

    /// <summary>All tokens that came from the same login share a family id.</summary>
    public Guid FamilyId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevokedReason { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }
    public string? CreatedByIp { get; private set; }
    public string? UserAgent { get; private set; }

    private RefreshToken() { } // EF

    public RefreshToken(Guid userId, string tokenHash, Guid familyId, DateTime nowUtc, TimeSpan lifetime,
        string? ip, string? userAgent)
    {
        UserId = userId;
        TokenHash = tokenHash;
        FamilyId = familyId;
        CreatedAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.Add(lifetime);
        CreatedByIp = ip;
        UserAgent = userAgent is { Length: > 256 } ? userAgent[..256] : userAgent;
    }

    public bool IsActive(DateTime nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;

    /// <summary>Already rotated (or revoked) and now presented again.</summary>
    public bool WasReplaced => ReplacedByTokenId is not null;

    public void Revoke(DateTime nowUtc, string reason, Guid? replacedBy = null)
    {
        if (RevokedAtUtc is not null) return;
        RevokedAtUtc = nowUtc;
        RevokedReason = reason;
        ReplacedByTokenId = replacedBy;
    }
}
