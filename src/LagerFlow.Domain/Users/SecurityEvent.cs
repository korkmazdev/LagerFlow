namespace LagerFlow.Domain.Users;

public enum SecurityEventType
{
    LoginSucceeded = 0,
    LoginFailed = 1,
    AccountLockedOut = 2,
    LoginBlocked = 3,          // correct or not, the account was locked/disabled
    Registered = 4,
    LoggedOut = 5,
    LoggedOutEverywhere = 6,
    PasswordChanged = 7,
    RefreshTokenReuse = 8,     // possible token theft
    RoleChanged = 9,
    UserDisabled = 10,
    UserEnabled = 11,
    MfaEnabled = 12,
    MfaDisabled = 13,
    MfaFailed = 14,
    RecoveryCodeUsed = 15,
    MfaReset = 16              // an admin turned off someone else's 2FA (lost phone)
}

/// <summary>
/// Append-only security audit log. Never stores passwords or tokens -
/// just what happened, to whom, from where and by whom.
/// </summary>
public class SecurityEvent
{
    public long Id { get; private set; }
    public SecurityEventType Type { get; private set; }
    public Guid? UserId { get; private set; }

    /// <summary>The account the event is about (also set for failed logins on unknown emails).</summary>
    public string? Email { get; private set; }

    /// <summary>Who did it, if different from the account (e.g. the admin who changed a role).</summary>
    public string? Actor { get; private set; }

    public string? IpAddress { get; private set; }
    public string? Details { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private SecurityEvent() { } // EF

    public SecurityEvent(SecurityEventType type, Guid? userId, string? email, string? actor, string? ip,
        string? details, DateTime nowUtc)
    {
        Type = type;
        UserId = userId;
        Email = email is { Length: > 256 } ? email[..256] : email;
        Actor = actor;
        IpAddress = ip;
        Details = details;
        CreatedAtUtc = nowUtc;
    }
}
