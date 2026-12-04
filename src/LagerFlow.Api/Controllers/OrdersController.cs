using System.Security.Claims;
using FluentValidation;
using LagerFlow.Api.Extensions;
using LagerFlow.Application.Common;
using LagerFlow.Application.Dashboard;
using LagerFlow.Application.Orders;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Controllers;

[ApiController]
[Route("api/orders")]
public class OrdersController(OrderService orders, DashboardService dashboard) : ControllerBase
{
    // Staff (admin + warehouse) work with everyone's orders, customers only with their own.
    private bool CanProcessAll =>
        Permissions.ForRole(User.FindFirst(ClaimTypes.Role)?.Value ?? "").Contains(Permissions.OrdersProcess);

    // The email comes from the validated token, never from the request body,
    // otherwise a user could just place / read orders as someone else.
    private string CurrentEmail => User.FindFirst("email")?.Value
        ?? throw new UnauthorizedAccessException();

    [HttpGet]
    public async Task<ActionResult<PagedResult<OrderDto>>> List(
        [FromQuery] OrderStatus? status, [FromQuery] string? search, [FromQuery] OrderSource? source,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var email = CanProcessAll ? null : CurrentEmail;
        if (search?.Length > 100) search = search[..100];
        return Ok(await orders.ListAsync(email, status, page, pageSize, ct, search, source));
    }

    /// <summary>One pick list for all confirmed orders, sorted by warehouse location.</summary>
    [HttpGet("pick-list")]
    [Authorize(Policy = Policies.OrdersProcess)]
    public async Task<ActionResult<PickList>> PickList([FromServices] PickListService pickLists, CancellationToken ct) =>
        Ok(await pickLists.ForConfirmedOrdersAsync(ct));

    public record BatchRequest(List<Guid> Ids);

    [HttpPost("confirm")]
    [Authorize(Policy = Policies.OrdersProcess)]
    public async Task<ActionResult<IReadOnlyList<OrderService.BatchResult>>> ConfirmMany(BatchRequest req, CancellationToken ct) =>
        Ok(await orders.ConfirmManyAsync(req.Ids, ct));

    /// <summary>Order counts per status - all orders for admins, own orders for users.</summary>
    [HttpGet("stats")]
    public async Task<ActionResult<OrderStatsDto>> Stats(CancellationToken ct) =>
        Ok(await dashboard.GetOrderStatsAsync(CanProcessAll ? null : CurrentEmail, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await orders.GetAsync(id, CanProcessAll ? null : CurrentEmail, ct));

    public record PlaceOrderRequest(List<OrderLineRequest> Lines);

    [HttpPost]
    public async Task<ActionResult<OrderDto>> Create(
        PlaceOrderRequest req, IValidator<CreateOrderRequest> validator, CancellationToken ct)
    {
        var request = new CreateOrderRequest(CurrentEmail, req.Lines);
        await validator.ValidateAndThrowAsync(request, ct);

        var created = await orders.CreateAsync(request, OrderSource.Api, externalId: null, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = Policies.OrdersProcess)]
    public async Task<ActionResult<OrderDto>> Confirm(Guid id, CancellationToken ct) =>
        Ok(await orders.ConfirmAsync(id, ct));

    [HttpPost("{id:guid}/ship")]
    [Authorize(Policy = Policies.OrdersProcess)]
    public async Task<ActionResult<OrderDto>> Ship(Guid id, CancellationToken ct) =>
        Ok(await orders.ShipAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<OrderDto>> Cancel(Guid id, CancellationToken ct)
    {
        // ownership check: GetAsync throws 404 if the order isn't the user's
        if (!CanProcessAll) await orders.GetAsync(id, CurrentEmail, ct);
        return Ok(await orders.CancelAsync(id, ct));
    }
}
