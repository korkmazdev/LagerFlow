using LagerFlow.Domain.Integration;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Abstractions;

// I went back and forth on adding a repository per aggregate. With EF Core
// the DbContext already is a unit of work + repository, so wrapping it again
// mostly added boilerplate. Exposing the sets through an interface keeps the
// Application layer testable without depending on Infrastructure.
public interface IAppDbContext
{
    Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }

    DbSet<Product> Products { get; }
    DbSet<Order> Orders { get; }
    DbSet<AppUser> Users { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<FailedErpImport> FailedErpImports { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<SecurityEvent> SecurityEvents { get; }
    DbSet<MfaRecoveryCode> MfaRecoveryCodes { get; }
    DbSet<Domain.Notifications.Notification> Notifications { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
