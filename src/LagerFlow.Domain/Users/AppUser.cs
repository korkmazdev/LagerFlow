using LagerFlow.Domain.Common;

namespace LagerFlow.Domain.Users;

public static class Roles
{
    public const string Admin = "Admin";

    /// <summary>Warehouse staff: handles stock and orders, but not catalogue, users or integration.</summary>
    public const string Warehouse = "Warehouse";

    public const string User = "User";

    public static readonly IReadOnlyList<string> All = [Admin, Warehouse, User];

    public static bool IsValid(string role) => All.Contains(role);
}

public class AppUser
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Email { get; private set; } = null!;

    // Only the hash is stored (PBKDF2 via ASP.NET Core's PasswordHasher).
    public string PasswordHash { get; private set; } = null!;
    public string Role { get; private set; } = Roles.User;

    // Simple lockout so the login endpoint can't be brute forced forever.
    public int FailedLoginCount { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }

    /// <summary>Disabled by an admin. Unlike a lockout this doesn't expire.</summary>
    public bool IsDisabled { get; private set; }

    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; private set; }

    private AppUser() { } // EF

    public AppUser(string email, string passwordHash, string role)
    {
        if (!Roles.IsValid(role)) throw new DomainException($"Unknown role '{role}'.");
        Email = email.Trim().ToLowerInvariant();
        PasswordHash = passwordHash;
        Role = role;
    }

    public bool IsLockedOut(DateTime nowUtc) => LockedUntilUtc is not null && LockedUntilUtc > nowUtc;

    public bool CanSignIn(DateTime nowUtc) => !IsDisabled && !IsLockedOut(nowUtc);

    /// <returns>true if this attempt caused the account to be locked.</returns>
    public bool RegisterFailedLogin(DateTime nowUtc)
    {
        FailedLoginCount++;
        if (FailedLoginCount < MaxFailedLogins) return false;

        LockedUntilUtc = nowUtc.Add(LockoutDuration);
        FailedLoginCount = 0;
        return true;
    }

    public void RegisterSuccessfulLogin(DateTime nowUtc)
    {
        FailedLoginCount = 0;
        LockedUntilUtc = null;
        LastLoginAtUtc = nowUtc;
    }

    public void UpdatePasswordHash(string newHash) => PasswordHash = newHash;

    public void ChangeRole(string role)
    {
        if (!Roles.IsValid(role)) throw new DomainException($"Unknown role '{role}'.");
        Role = role;
    }

    public void Disable() => IsDisabled = true;

    public void Enable()
    {
        IsDisabled = false;
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }
}
