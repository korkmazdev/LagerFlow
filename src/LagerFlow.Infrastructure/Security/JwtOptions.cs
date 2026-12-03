using System.ComponentModel.DataAnnotations;

namespace LagerFlow.Infrastructure.Security;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; init; } = null!;
    [Required] public string Audience { get; init; } = null!;

    // Never commit a real key. Locally it comes from user-secrets / docker env,
    // in production from a secret store (e.g. Azure Key Vault).
    [Required, MinLength(32, ErrorMessage = "Jwt:SigningKey must be at least 32 characters (256 bit).")]
    public string SigningKey { get; init; } = null!;

    // Short-lived on purpose: it can't be revoked, so a role change or a disabled
    // account takes effect at the latest when it expires. The refresh token keeps the user signed in.
    [Range(1, 60)] public int AccessTokenMinutes { get; init; } = 15;

    [Range(1, 90)] public int RefreshTokenDays { get; init; } = 7;
}
