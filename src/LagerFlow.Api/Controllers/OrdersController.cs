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
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // The email comes from the validated token, never from the request body,
    // otherwise a user could just place / read orders as someone else.
    private string CurrentEmail => User.FindFirst("email")?.Value
        ?? throw new UnauthorizedAccessException();

    [HttpGet]
    public async Task<ActionResult<PagedResult<OrderDto>>> List(
        [FromQuery] OrderStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        // admins see everything, normal users only their own orders
        var email = IsAdmin ? null : CurrentEmail;
        return Ok(await orders.ListAsync(email, status, page, pageSize, ct));
    }

    /// <summary>Order counts per status - all orders for admins, own orders for users.</summary>
    [HttpGet("stats")]
    public async Task<ActionResult<OrderStatsDto>> Stats(CancellationToken ct) =>
        Ok(await dashboard.GetOrderStatsAsync(IsAdmin ? null : CurrentEmail, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await orders.GetAsync(id, IsAdmin ? null : CurrentEmail, ct));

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
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<OrderDto>> Confirm(Guid id, CancellationToken ct) =>
        Ok(await orders.ConfirmAsync(id, ct));

    [HttpPost("{id:guid}/ship")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<OrderDto>> Ship(Guid id, CancellationToken ct) =>
        Ok(await orders.ShipAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<OrderDto>> Cancel(Guid id, CancellationToken ct)
    {
        // ownership check: GetAsync throws 404 if the order isn't the user's
        if (!IsAdmin) await orders.GetAsync(id, CurrentEmail, ct);
        return Ok(await orders.CancelAsync(id, ct));
    }
}
