using LagerFlow.Api.Extensions;
using LagerFlow.Application.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Controllers;

/// <summary>What the event consumer in the worker produced - shown as an activity feed for staff.</summary>
[ApiController]
[Route("api/notifications")]
[Authorize(Policy = Policies.DashboardView)]
public class NotificationsController(NotificationQueries notifications) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> Latest([FromQuery] int take = 20, CancellationToken ct = default) =>
        Ok(await notifications.LatestAsync(take, ct));
}
