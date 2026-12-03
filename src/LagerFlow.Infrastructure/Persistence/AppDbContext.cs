using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Orders;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
