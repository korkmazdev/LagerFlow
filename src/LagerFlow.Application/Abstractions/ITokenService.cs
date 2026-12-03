using LagerFlow.Domain.Users;

namespace LagerFlow.Application.Abstractions;

public interface ITokenService
{
    (string Token, DateTime ExpiresAtUtc) CreateAccessToken(AppUser user);

    TimeSpan RefreshTokenLifetime { get; }

    /// <summary>
    /// Short-lived proof that the password step passed, handed to the client while it
    /// asks for the 2FA code. Uses its own audience, so it is useless as an access token.
    /// </summary>
    string CreateMfaChallenge(AppUser user);

    /// <returns>The user id, or null if the challenge is invalid or expired.</returns>
    Task<Guid?> ReadMfaChallengeAsync(string challenge);
}
