namespace LagerFlow.Domain.Users;

public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";
}

public class AppUser
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Email { get; private set; } = null!;

    // Only the hash is stored (PBKDF2 via ASP.NET Core's PasswordHasher).
    public string PasswordHash { get; private set; } = null!;
    public string Role { get; private set; } = Roles.User;

    // Simple lockout so the login endpoint can't be brute forced forever.
    public int FailedLoginCount { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }

    private AppUser() { } // EF

    public AppUser(string email, string passwordHash, string role)
    {
        Email = email.Trim().ToLowerInvariant();
        PasswordHash = passwordHash;
        Role = role;
    }

    public bool IsLockedOut(DateTime nowUtc) => LockedUntilUtc is not null && LockedUntilUtc > nowUtc;

    public void RegisterFailedLogin(DateTime nowUtc)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= 5)
        {
            LockedUntilUtc = nowUtc.AddMinutes(15);
            FailedLoginCount = 0;
        }
    }

    public void RegisterSuccessfulLogin()
    {
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }

    public void UpdatePasswordHash(string newHash) => PasswordHash = newHash;
}
