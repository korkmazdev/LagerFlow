using LagerFlow.Domain.Users;
using Microsoft.AspNetCore.Identity;
using IAppPasswordHasher = LagerFlow.Application.Abstractions.IPasswordHasher;

namespace LagerFlow.Infrastructure.Security;

/// <summary>
/// Thin wrapper around ASP.NET Core Identity's hasher (PBKDF2-HMAC-SHA512,
/// 100k iterations, random salt). No point rolling my own crypto.
/// </summary>
public class PasswordHasher : IAppPasswordHasher
{
    private readonly PasswordHasher<AppUser> _inner = new();

    public string Hash(string password) => _inner.HashPassword(null!, password);

    public bool Verify(string hash, string password, out bool needsRehash)
    {
        var result = _inner.VerifyHashedPassword(null!, hash, password);
        needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return result != PasswordVerificationResult.Failed;
    }
}
