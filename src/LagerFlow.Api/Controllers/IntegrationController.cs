using LagerFlow.Api.Extensions;
using LagerFlow.Application.Integration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Controllers;

/// <summary>ERP orders that couldn't be imported (dead-letter queue).</summary>
[ApiController]
[Route("api/integration/failed-imports")]
[Authorize(Policy = Policies.IntegrationManage)]
public class IntegrationController(FailedImportService failedImports) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FailedImportDto>>> List(CancellationToken ct) =>
        Ok(await failedImports.ListOpenAsync(ct));

    // 200 with Imported=false when the order still breaks a rule (e.g. still out of stock):
    // the retry itself worked, the outcome just wasn't what the admin hoped for.
    [HttpPost("{id:guid}/retry")]
    public async Task<ActionResult<RetryResult>> Retry(Guid id, CancellationToken ct) =>
        Ok(await failedImports.RetryAsync(id, ct));

    [HttpPost("{id:guid}/dismiss")]
    public async Task<IActionResult> Dismiss(Guid id, CancellationToken ct)
    {
        await failedImports.DismissAsync(id, ct);
        return NoContent();
    }
}
