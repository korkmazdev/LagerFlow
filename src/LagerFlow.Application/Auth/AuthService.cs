using FluentValidation;
using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Auth;

public record RegisterRequest(string Email, string Password);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, string Role);

public class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        // Length over complexity rules (in line with NIST 800-63B).
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
    }
}

public class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens, TimeProvider clock)
{
    // Same message for "no such user" and "wrong password" so the endpoint
    // can't be used to find out which emails are registered.
    private const string InvalidCredentials = "Invalid email or password.";

    public async Task<AuthResponse> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new AuthException("Could not register with these details.");

        // Self-registration always gives the User role. Admins are seeded/created separately.
        var user = new AppUser(email, hasher.Hash(req.Password), Roles.User);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        var (token, expires) = tokens.CreateToken(user);
        return new AuthResponse(token, expires, user.Role);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            // Hash anyway so a missing user takes roughly as long as a wrong password (timing).
            hasher.Hash(req.Password);
            throw new AuthException(InvalidCredentials);
        }

        if (user.IsLockedOut(now))
            throw new AuthException("Account is temporarily locked. Try again later.");

        if (!hasher.Verify(user.PasswordHash, req.Password, out var needsRehash))
        {
            user.RegisterFailedLogin(now);
            await db.SaveChangesAsync(ct);
            throw new AuthException(InvalidCredentials);
        }

        if (needsRehash) user.UpdatePasswordHash(hasher.Hash(req.Password));
        user.RegisterSuccessfulLogin();
        await db.SaveChangesAsync(ct);

        var (token, expires) = tokens.CreateToken(user);
        return new AuthResponse(token, expires, user.Role);
    }
}

public class AuthException(string message) : Exception(message);
