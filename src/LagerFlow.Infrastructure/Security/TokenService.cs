using System.Security.Claims;
using System.Text;
using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Users;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LagerFlow.Infrastructure.Security;

public class TokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    private readonly JwtOptions _opt = options.Value;

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(_opt.RefreshTokenDays);

    private static readonly TimeSpan MfaChallengeLifetime = TimeSpan.FromMinutes(5);
    private string MfaAudience => _opt.Audience + ":mfa";
    private SymmetricSecurityKey Key => new(Encoding.UTF8.GetBytes(_opt.SigningKey));

    public string CreateMfaChallenge(AppUser user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _opt.Issuer,
            Audience = MfaAudience, // the API's bearer auth only accepts _opt.Audience
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(MfaChallengeLifetime),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
            // no email / role claims: this token proves only "password was correct for this id"
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString())])
        });
    }

    public async Task<Guid?> ReadMfaChallengeAsync(string challenge)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(challenge, new TokenValidationParameters
        {
            ValidIssuer = _opt.Issuer,
            ValidAudience = MfaAudience,
            IssuerSigningKey = Key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            LifetimeValidator = (nbf, exp, _, _) => exp > clock.GetUtcNow().UtcDateTime
        });
        return result.IsValid && Guid.TryParse(result.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : null;
    }

    public (string Token, DateTime ExpiresAtUtc) CreateAccessToken(AppUser user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_opt.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _opt.Issuer,
            Audience = _opt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, user.Role)
            ])
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
