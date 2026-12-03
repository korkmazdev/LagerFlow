using LagerFlow.Api.Extensions;
using LagerFlow.Api.Security;
using LagerFlow.Application.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;

namespace LagerFlow.Api.Controllers;

/// <summary>Two-factor settings for the signed-in user. The login step itself is in AuthController.</summary>
[ApiController]
[Route("api/auth/mfa")]
public class MfaController(MfaService mfa) : ControllerBase
{
    public record SetupResponse(string Secret, string OtpAuthUri, string QrCodeDataUri);

    [HttpPost("setup")]
    public async Task<ActionResult<SetupResponse>> Setup(CancellationToken ct)
    {
        var setup = await mfa.BeginSetupAsync(User.GetUserId(), ct);

        // QR rendered server side as a PNG data: URI - the CSP allows data: images,
        // and the frontend doesn't need a QR library (one npm dependency less to audit).
        using var data = QRCodeGenerator.GenerateQrCode(setup.OtpAuthUri, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(6);

        // the secret is sensitive - make sure no proxy or browser cache keeps this response
        Response.Headers.CacheControl = "no-store";
        return Ok(new SetupResponse(setup.Secret, setup.OtpAuthUri, "data:image/png;base64," + Convert.ToBase64String(png)));
    }

    [HttpPost("enable")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<RecoveryCodesResponse>> Enable(MfaCodeRequest req, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mfa.ConfirmSetupAsync(User.GetUserId(), req, ct));
    }

    [HttpPost("disable")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Disable(MfaDisableRequest req, CancellationToken ct)
    {
        await mfa.DisableAsync(User.GetUserId(), req, ct);
        return NoContent();
    }

    [HttpPost("recovery-codes")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<RecoveryCodesResponse>> RegenerateRecoveryCodes(MfaDisableRequest req, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mfa.RegenerateRecoveryCodesAsync(User.GetUserId(), req, ct));
    }
}
