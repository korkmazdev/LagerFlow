using LagerFlow.Domain.Users;

namespace LagerFlow.Application.Abstractions;

public interface ITokenService
{
    (string Token, DateTime ExpiresAtUtc) CreateAccessToken(AppUser user);

    TimeSpan RefreshTokenLifetime { get; }
}
