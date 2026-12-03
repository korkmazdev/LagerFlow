using LagerFlow.Api.Extensions;
using LagerFlow.Application.Common;
using LagerFlow.Application.Users;
using LagerFlow.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = Policies.UsersManage)]
public class UsersController(UserAdminService users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<UserDto>>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        Ok(await users.ListAsync(search, page, pageSize, ct));

    [HttpGet("roles")]
    public ActionResult<object> Roles() =>
        Ok(Domain.Users.Roles.All.Select(r => new { role = r, permissions = Permissions.ForRole(r) }));

    [HttpPut("{id:guid}/role")]
    public async Task<ActionResult<UserDto>> ChangeRole(Guid id, ChangeRoleRequest req, CancellationToken ct) =>
        Ok(await users.ChangeRoleAsync(id, req.Role, ct));

    [HttpPost("{id:guid}/disable")]
    public async Task<ActionResult<UserDto>> Disable(Guid id, CancellationToken ct) =>
        Ok(await users.DisableAsync(id, ct));

    [HttpPost("{id:guid}/reset-mfa")]
    public async Task<ActionResult<UserDto>> ResetMfa(Guid id, CancellationToken ct) =>
        Ok(await users.ResetMfaAsync(id, ct));

    [HttpPost("{id:guid}/enable")]
    public async Task<ActionResult<UserDto>> Enable(Guid id, CancellationToken ct) =>
        Ok(await users.EnableAsync(id, ct));
}

[ApiController]
[Route("api/security-events")]
[Authorize(Policy = Policies.UsersManage)]
public class SecurityEventsController(UserAdminService users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SecurityEventDto>>> List(
        [FromQuery] string? type, [FromQuery] string? email, [FromQuery] int take = 100, CancellationToken ct = default) =>
        Ok(await users.SecurityEventsAsync(type, email, take, ct));
}
