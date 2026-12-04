using LagerFlow.Application.Abstractions;
using System.Diagnostics;
using System.Text.Json;
using LagerFlow.Domain.Common;
using LagerFlow.Domain.Integration;
using LagerFlow.Domain.Notifications;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using LagerFlow.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LagerFlow.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser, HybridCache cache)
    : DbContext(options), IAppDbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<FailedErpImport> FailedErpImports => Set<FailedErpImport>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();
    public DbSet<MfaRecoveryCode> MfaRecoveryCodes => Set<MfaRecoveryCode>();
    public DbSet<Notification> Notifications => Set<Notification>();

    // infrastructure-only tables, not exposed through IAppDbContext
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQL Server's datetime2 has no time zone, so EF reads values back as
        // DateTimeKind.Unspecified and they get serialised without a "Z".
        // Everything we store is UTC, so say so when reading.
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();
        builder.Properties<DateTime?>().HaveConversion<NullableUtcConverter>();
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Stamp new ledger rows with who caused them. Done here rather than in
        // the domain so Product doesn't need to know about the logged-in user.
        foreach (var entry in ChangeTracker.Entries<StockMovement>().Where(e => e.State == EntityState.Added))
            entry.Entity.SetCreatedBy(currentUser.Name);
        foreach (var entry in ChangeTracker.Entries<OrderStatusChange>().Where(e => e.State == EntityState.Added))
            entry.Entity.SetChangedBy(currentUser.Name);

        WriteDomainEventsToOutbox();
        return SaveAndInvalidateAsync(ct);
    }

    private async Task<int> SaveAndInvalidateAsync(CancellationToken ct)
    {
        // Decided before saving - afterwards every entry is "Unchanged".
        // Central on purpose: a new endpoint that changes orders can't forget to clear the cache.
        var affectsDashboard = ChangeTracker.Entries()
            .Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                      && e.Entity is Order or OrderLine or Product or FailedErpImport);

        var result = await base.SaveChangesAsync(ct);

        if (affectsDashboard)
            await cache.RemoveByTagAsync(Application.Dashboard.DashboardService.CacheTag, ct);
        return result;
    }

    private void WriteDomainEventsToOutbox()
    {
        var aggregates = ChangeTracker.Entries<AggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        var traceParent = Activity.Current?.Id; // W3C format, e.g. 00-<trace>-<span>-01
        foreach (var aggregate in aggregates)
        {
            foreach (var e in aggregate.DomainEvents)
            {
                var type = (string)e.GetType().GetProperty(nameof(IDomainEvent.EventType))!.GetValue(null)!;
                OutboxMessages.Add(new OutboxMessage(type, JsonSerializer.Serialize(e, e.GetType(), JsonOptions),
                    DateTime.UtcNow, traceParent));
            }
            aggregate.ClearDomainEvents();
        }
    }

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private class NullableUtcConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? v.Value.ToUniversalTime() : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}
