using LagerFlow.Application.Abstractions;

namespace LagerFlow.Api.Security;

public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private HttpContext? Http => accessor.HttpContext;

    // "anonymous" can only happen on [AllowAnonymous] endpoints (register/login),
    // which don't touch stock, so it shouldn't show up in the ledger.
    public string Name => Http?.User.FindFirst("email")?.Value ?? "anonymous";

    public Guid? UserId => Guid.TryParse(Http?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    // Behind nginx this is the proxy's address unless forwarded headers are enabled
    // (they are, see Program.cs - only trusted from the known proxy network).
    public string? IpAddress => Http?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;
}
