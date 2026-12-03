using FluentValidation;
using LagerFlow.Api.Extensions;
using LagerFlow.Api.Security;
using LagerFlow.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LagerFlow.Api.Controllers;

/// <summary>
/// Sign-in flow:
///  - login/register return a short-lived access token in the body (the SPA keeps it in memory only)
///    and set the refresh token as an httpOnly cookie that JavaScript can't read.
///  - when the access token expires the SPA calls /refresh; the browser sends the cookie automatically.
/// Cookie endpoints also require the X-LagerFlow-Client header (see <see cref="RefreshCookie"/>) as CSRF defence.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous, EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<AuthResponse>> Register(
        RegisterRequest req, IValidator<RegisterRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return SignIn(await auth.RegisterAsync(req, ct));
    }

    public record MfaRequiredResponse(bool MfaRequired, string ChallengeToken);

    /// <summary>Returns <see cref="AuthResponse"/>, or <see cref="MfaRequiredResponse"/> when the account has 2FA.</summary>
    [HttpPost("login")]
    [AllowAnonymous, EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login(
        LoginRequest req, IValidator<LoginRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        var result = await auth.LoginAsync(req, ct);
        // no cookie until the second factor is done
        if (result.MfaChallenge is not null) return Ok(new MfaRequiredResponse(true, result.MfaChallenge));
        return SignIn(result.Session!);
    }

    [HttpPost("mfa/verify")]
    [AllowAnonymous, EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<AuthResponse>> VerifyMfa(
        MfaVerifyRequest req, IValidator<MfaVerifyRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return SignIn(await auth.VerifyMfaAsync(req, ct));
    }

    [HttpPost("refresh")]
    [AllowAnonymous, EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
    {
        if (!RefreshCookie.HasClientHeader(Request)) return Forbid();
        try
        {
            return SignIn(await auth.RefreshAsync(RefreshCookie.Read(Request), ct));
        }
        catch (AuthException)
        {
            // dead token - clear it so the browser stops sending it
            RefreshCookie.Delete(Response);
            throw;
        }
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (!RefreshCookie.HasClientHeader(Request)) return Forbid();
        await auth.LogoutAsync(RefreshCookie.Read(Request), ct);
        RefreshCookie.Delete(Response);
        return NoContent();
    }

    /// <summary>Revoke every session of the current user (all devices).</summary>
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        await auth.LogoutEverywhereAsync(User.GetUserId(), ct);
        RefreshCookie.Delete(Response);
        return NoContent();
    }

    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<AuthResponse>> ChangePassword(
        ChangePasswordRequest req, IValidator<ChangePasswordRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return SignIn(await auth.ChangePasswordAsync(User.GetUserId(), req, ct));
    }

    [HttpGet("me")]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken ct) =>
        Ok(await auth.MeAsync(User.GetUserId(), ct));

    private OkObjectResult SignIn(AuthResult result)
    {
        RefreshCookie.Write(Response, result.RefreshToken, result.RefreshExpiresAtUtc, Request.IsHttps);
        return Ok(result.Response);
    }
}
