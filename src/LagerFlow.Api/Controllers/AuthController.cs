using FluentValidation;
using LagerFlow.Api.Extensions;
using LagerFlow.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LagerFlow.Api.Controllers;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(
        RegisterRequest req, IValidator<RegisterRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return Ok(await auth.RegisterAsync(req, ct));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(
        LoginRequest req, IValidator<LoginRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return Ok(await auth.LoginAsync(req, ct));
    }
}
