using LagerFlow.Application.Abstractions;

namespace LagerFlow.Api.Security;

public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    // "anonymous" can only happen on [AllowAnonymous] endpoints (register/login),
    // which don't touch stock, so it shouldn't show up in the ledger.
    public string Name => accessor.HttpContext?.User.FindFirst("email")?.Value ?? "anonymous";
}
