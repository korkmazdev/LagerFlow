using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Integration;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LagerFlow.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser)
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

        return base.SaveChangesAsync(ct);
    }

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private class NullableUtcConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? v.Value.ToUniversalTime() : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}
