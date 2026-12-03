using System.Text.Json;
using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Common;
using LagerFlow.Application.Orders;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Integration;
using LagerFlow.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Integration;

public record FailedImportDto(
    Guid Id, string ExternalId, string CustomerEmail, IReadOnlyList<OrderLineRequest> Lines,
    string Reason, int Attempts, DateTime FirstFailedAtUtc, DateTime LastAttemptAtUtc);

public record RetryResult(bool Imported, string? Reason, OrderDto? Order);

public class FailedImportService(IAppDbContext db, OrderService orders, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Called by the worker when an ERP order is rejected by our business rules.</summary>
    public async Task RecordAsync(string externalId, CreateOrderRequest payload, string reason, CancellationToken ct)
    {
        var existing = await db.FailedErpImports.FirstOrDefaultAsync(f => f.ExternalId == externalId, ct);
        if (existing is not null)
            existing.RegisterAttemptFailed(reason, Now);
        else
            db.FailedErpImports.Add(new FailedErpImport(externalId, JsonSerializer.Serialize(payload), reason, Now));

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<FailedImportDto>> ListOpenAsync(CancellationToken ct)
    {
        var rows = await db.FailedErpImports.AsNoTracking()
            .Where(f => f.ResolvedAtUtc == null)
            .OrderByDescending(f => f.LastAttemptAtUtc)
            .Take(100)
            .ToListAsync(ct);

        return rows.Select(f =>
        {
            var payload = Deserialize(f);
            return new FailedImportDto(f.Id, f.ExternalId, payload.CustomerEmail, payload.Lines,
                f.Reason, f.Attempts, f.FirstFailedAtUtc, f.LastAttemptAtUtc);
        }).ToList();
    }

    /// <summary>
    /// Try to import the stored order again (e.g. after restocking).
    /// A business-rule failure is not an exception here - it's an expected outcome, so it's returned.
    /// </summary>
    public async Task<RetryResult> RetryAsync(Guid id, CancellationToken ct)
    {
        var failure = await LoadOpenAsync(id, ct);
        try
        {
            // ExternalId keeps this idempotent: if it was imported in the meantime we get the existing order back
            var order = await orders.CreateAsync(Deserialize(failure), OrderSource.Erp, failure.ExternalId, ct);
            failure.MarkImported(Now);
            await db.SaveChangesAsync(ct);
            return new RetryResult(true, null, order);
        }
        catch (DomainException ex)
        {
            failure.RegisterAttemptFailed(ex.Message, Now);
            await db.SaveChangesAsync(ct);
            return new RetryResult(false, ex.Message, null);
        }
    }

    public async Task DismissAsync(Guid id, CancellationToken ct)
    {
        var failure = await LoadOpenAsync(id, ct);
        failure.Dismiss(Now);
        await db.SaveChangesAsync(ct);
    }

    private async Task<FailedErpImport> LoadOpenAsync(Guid id, CancellationToken ct) =>
        await db.FailedErpImports.FirstOrDefaultAsync(f => f.Id == id && f.ResolvedAtUtc == null, ct)
        ?? throw new NotFoundException("Failed import", id);

    private static CreateOrderRequest Deserialize(FailedErpImport f) =>
        JsonSerializer.Deserialize<CreateOrderRequest>(f.PayloadJson)
        ?? throw new InvalidOperationException($"Payload of failed import {f.Id} is empty.");
}
