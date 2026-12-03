using LagerFlow.Domain.Integration;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LagerFlow.Infrastructure.Persistence.Configurations;

internal class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.HasKey(p => p.Id);
        b.Property(p => p.Sku).HasMaxLength(32).IsRequired();
        b.HasIndex(p => p.Sku).IsUnique();
        b.Property(p => p.Name).HasMaxLength(200).IsRequired();
        b.Property(p => p.Price).HasPrecision(18, 2);
        b.Property(p => p.RowVersion).IsRowVersion();

        // last line of defence if the domain check is ever bypassed
        b.ToTable(t => t.HasCheckConstraint("CK_Products_Stock_NonNegative", "[StockQuantity] >= 0"));
        b.Navigation(p => p.Movements).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.HasKey(o => o.Id);
        b.Property(o => o.ExternalId).HasMaxLength(64);

        // Filtered so that API orders (ExternalId = null) don't collide.
        b.HasIndex(o => o.ExternalId).IsUnique().HasFilter("[ExternalId] IS NOT NULL");

        b.Property(o => o.CustomerEmail).HasMaxLength(256).IsRequired();
        b.HasIndex(o => o.CustomerEmail);
        b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(o => o.Source).HasConversion<string>().HasMaxLength(20);
        b.Ignore(o => o.Total);

        b.HasMany(o => o.Lines).WithOne().HasForeignKey("OrderId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> b)
    {
        b.HasKey(l => l.Id);
        b.Property(l => l.Sku).HasMaxLength(32).IsRequired();
        b.Property(l => l.UnitPrice).HasPrecision(18, 2);
    }
}

internal class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.ToTable("Users");
        b.HasKey(u => u.Id);
        b.Property(u => u.Email).HasMaxLength(256).IsRequired();
        b.HasIndex(u => u.Email).IsUnique();
        b.Property(u => u.PasswordHash).IsRequired();
        b.Property(u => u.Role).HasMaxLength(20).IsRequired();
        b.ToTable(t => t.HasCheckConstraint("CK_Users_Role", "[Role] IN ('Admin', 'Warehouse', 'User')"));
        b.Property(u => u.TotpSecretEncrypted).HasMaxLength(200);
        b.Property(u => u.PendingTotpSecretEncrypted).HasMaxLength(200);
    }
}

internal class MfaRecoveryCodeConfiguration : IEntityTypeConfiguration<MfaRecoveryCode>
{
    public void Configure(EntityTypeBuilder<MfaRecoveryCode> b)
    {
        b.ToTable("MfaRecoveryCodes");
        b.HasKey(c => c.Id);
        b.Property(c => c.CodeHash).HasMaxLength(64).IsFixedLength().IsRequired();
        b.HasIndex(c => new { c.UserId, c.CodeHash }).IsUnique();
        b.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).UseIdentityColumn();
        b.Property(m => m.Reason).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.CreatedBy).HasMaxLength(256);
        b.HasOne<Product>().WithMany(p => p.Movements).HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);

        // history is always read per product, newest first
        b.HasIndex(m => new { m.ProductId, m.Id });
    }
}

internal class FailedErpImportConfiguration : IEntityTypeConfiguration<FailedErpImport>
{
    public void Configure(EntityTypeBuilder<FailedErpImport> b)
    {
        b.HasKey(f => f.Id);
        b.Property(f => f.ExternalId).HasMaxLength(64).IsRequired();
        b.HasIndex(f => f.ExternalId).IsUnique();
        b.Property(f => f.Reason).HasMaxLength(1000);
        b.Property(f => f.Resolution).HasConversion<string>().HasMaxLength(20);
        b.Ignore(f => f.IsOpen);
        b.HasIndex(f => f.ResolvedAtUtc);
    }
}

internal class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.HasKey(t => t.Id);
        b.Property(t => t.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired(); // SHA-256 as hex
        b.HasIndex(t => t.TokenHash).IsUnique();
        b.HasIndex(t => t.FamilyId);
        b.HasIndex(t => new { t.UserId, t.RevokedAtUtc });
        b.Property(t => t.RevokedReason).HasMaxLength(50);
        b.Property(t => t.CreatedByIp).HasMaxLength(45); // fits IPv6
        b.Property(t => t.UserAgent).HasMaxLength(256);
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> b)
    {
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).UseIdentityColumn();
        b.Property(e => e.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(e => e.Email).HasMaxLength(256);
        b.Property(e => e.Actor).HasMaxLength(256);
        b.Property(e => e.IpAddress).HasMaxLength(45);
        b.Property(e => e.Details).HasMaxLength(500);
        b.HasIndex(e => e.CreatedAtUtc);
        b.HasIndex(e => e.Email);
    }
}
