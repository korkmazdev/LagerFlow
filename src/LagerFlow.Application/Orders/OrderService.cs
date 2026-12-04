using FluentValidation;
using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Common;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Orders;

/// <summary>Name and location are looked up from the product (the line itself only keeps SKU + price).</summary>
public record OrderLineDto(string Sku, decimal UnitPrice, int Quantity, string? Name = null, string? Location = null);

/// <param name="ChangedBy">Null for customers: who on the staff handled it is internal.</param>
public record OrderStatusChangeDto(string Status, DateTime AtUtc, string? ChangedBy);

/// <param name="History">Only filled in on GET /api/orders/{id}; the list doesn't need it.</param>
public record OrderDto(
    Guid Id,
    string? ExternalId,
    string Source,
    string CustomerEmail,
    string Status,
    DateTime CreatedAtUtc,
    decimal Total,
    IReadOnlyList<OrderLineDto> Lines,
    IReadOnlyList<OrderStatusChangeDto>? History = null);

public record OrderLineRequest(string Sku, int Quantity);

public record CreateOrderRequest(string CustomerEmail, List<OrderLineRequest> Lines);

public class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderValidator()
    {
        RuleFor(x => x.CustomerEmail).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 50).WithMessage("Max 50 lines per order.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.Sku).NotEmpty().MaximumLength(32);
            line.RuleFor(l => l.Quantity).InclusiveBetween(1, 1000);
        });
    }
}

public class OrderService(IAppDbContext db)
{
    public async Task<PagedResult<OrderDto>> ListAsync(
        string? customerEmail, OrderStatus? status, int page, int pageSize, CancellationToken ct,
        string? search = null, OrderSource? source = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100); // never let a client ask for the whole table

        var query = db.Orders.AsNoTracking().Include(o => o.Lines).AsQueryable();

        if (customerEmail is not null)
            query = query.Where(o => o.CustomerEmail == customerEmail.ToLowerInvariant());
        if (status is not null)
            query = query.Where(o => o.Status == status);
        if (source is not null)
            query = query.Where(o => o.Source == source);
        if (!string.IsNullOrWhiteSpace(search))
        {
            // customer email, ERP order number, or the start of our own order id ("#22f1acd1" in the UI)
            var term = search.Trim().TrimStart('#').ToLowerInvariant();
            query = query.Where(o => o.CustomerEmail.Contains(term)
                                     || (o.ExternalId != null && o.ExternalId.ToLower().Contains(term))
                                     || o.Id.ToString().StartsWith(term));
        }

        var total = await query.CountAsync(ct);
        var orders = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<OrderDto>(orders.Select(ToDto).ToList(), page, pageSize, total);
    }

    /// <param name="ownerEmail">If set, the order must belong to this customer (non-admin callers).</param>
    public async Task<OrderDto> GetAsync(Guid id, string? ownerEmail, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).Include(o => o.History)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        // Return 404 instead of 403 for other people's orders, so we don't
        // confirm that an order id exists.
        if (order is null || (ownerEmail is not null && order.CustomerEmail != ownerEmail.ToLowerInvariant()))
            throw new NotFoundException("Order", id);

        // add product name + warehouse location for the detail view / pick list
        var productIds = order.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Name, p.Location }, ct);

        var dto = ToDto(order);
        return dto with
        {
            Lines = order.Lines.Select(l => new OrderLineDto(l.Sku, l.UnitPrice, l.Quantity,
                products.GetValueOrDefault(l.ProductId)?.Name,
                ownerEmail is null ? products.GetValueOrDefault(l.ProductId)?.Location : null)).ToList(), // shelves are internal
            History = order.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id)
                .Select(h => new OrderStatusChangeDto(h.Status.ToString(), h.AtUtc, ownerEmail is null ? h.ChangedBy : null))
                .ToList()
        };
    }

    public record BatchResult(Guid Id, bool Succeeded, string? Error);

    /// <summary>
    /// Confirm many orders in one go. Each order is its own transaction: one order that can't
    /// be confirmed (already cancelled, say) shouldn't stop the other 49.
    /// </summary>
    public async Task<IReadOnlyList<BatchResult>> ConfirmManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var results = new List<BatchResult>(ids.Count);
        foreach (var id in ids.Distinct().Take(100))
        {
            try
            {
                await ConfirmAsync(id, ct);
                results.Add(new BatchResult(id, true, null));
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException or ConflictException)
            {
                db.ChangeTracker.Clear(); // don't let a failed order's tracked state leak into the next save
                results.Add(new BatchResult(id, false, ex.Message));
            }
        }
        return results;
    }

    public async Task<OrderDto> CreateAsync(
        CreateOrderRequest req, OrderSource source, string? externalId, CancellationToken ct)
    {
        if (externalId is not null)
        {
            // Idempotency: the ERP retries on timeouts, so the same order can
            // arrive more than once. Return what we already have.
            var existing = await db.Orders.AsNoTracking().Include(o => o.Lines)
                .FirstOrDefaultAsync(o => o.ExternalId == externalId, ct);
            if (existing is not null) return ToDto(existing);
        }

        var skus = req.Lines.Select(l => l.Sku.Trim().ToUpperInvariant()).Distinct().ToList();
        var products = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku, ct);

        var missing = skus.Except(products.Keys).ToList();
        if (missing.Count > 0)
            throw new DomainException($"Unknown SKU(s): {string.Join(", ", missing)}");

        var order = new Order(req.CustomerEmail, source, externalId);
        foreach (var line in req.Lines)
            order.AddLine(products[line.Sku.Trim().ToUpperInvariant()], line.Quantity);
        order.Place();

        db.Orders.Add(order);
        await SaveHandlingConcurrencyAsync(ct);

        var sourceTag = new KeyValuePair<string, object?>("source", source.ToString());
        AppMetrics.OrdersPlaced.Add(1, sourceTag);
        AppMetrics.Revenue.Add((double)order.Total, sourceTag);
        return ToDto(order);
    }

    public async Task<OrderDto> ConfirmAsync(Guid id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        order.Confirm();
        AppMetrics.OrderTransitions.Add(1, new KeyValuePair<string, object?>("status", "Confirmed"));
        await SaveHandlingConcurrencyAsync(ct);
        return ToDto(order);
    }

    public async Task<OrderDto> ShipAsync(Guid id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        order.Ship();
        AppMetrics.OrderTransitions.Add(1, new KeyValuePair<string, object?>("status", "Shipped"));
        await SaveHandlingConcurrencyAsync(ct);
        return ToDto(order);
    }

    public async Task<OrderDto> CancelAsync(Guid id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        order.Cancel();
        AppMetrics.OrderTransitions.Add(1, new KeyValuePair<string, object?>("status", "Cancelled"));

        // give the reserved stock back
        var productIds = order.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var line in order.Lines)
            products[line.ProductId].Release(line.Quantity, order.Id);

        await SaveHandlingConcurrencyAsync(ct);
        return ToDto(order);
    }

    private async Task<Order> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException("Order", id);

    private async Task SaveHandlingConcurrencyAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Stock changed between read and write. Simplest correct thing is
            // to let the client retry rather than silently overselling.
            AppMetrics.StockConflicts.Add(1);
            throw new ConflictException("Stock was updated by another request. Please try again.");
        }
    }

    private static OrderDto ToDto(Order o) => new(
        o.Id, o.ExternalId, o.Source.ToString(), o.CustomerEmail, o.Status.ToString(), o.CreatedAtUtc, o.Total,
        o.Lines.Select(l => new OrderLineDto(l.Sku, l.UnitPrice, l.Quantity)).ToList());
}
