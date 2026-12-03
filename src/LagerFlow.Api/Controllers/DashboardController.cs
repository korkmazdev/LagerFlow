using LagerFlow.Api.Extensions;
using LagerFlow.Application.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Policy = Policies.DashboardView)]
public class DashboardController(DashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get(CancellationToken ct) => Ok(await dashboard.GetAsync(ct));
}
