using LagerFlow.Application.Abstractions;
using LagerFlow.Domain.Products;
using LagerFlow.Domain.Users;
using LagerFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Api.Extensions;

public static class SeedExtensions
{
    /// <summary>
    /// Dev only. In a real deployment migrations run as a separate step in the
    /// pipeline, not on app startup (multiple instances would race each other).
    /// </summary>
    public static async Task ApplyMigrationsAndSeedAsync(this IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        await db.Database.MigrateAsync();

        var adminEmail = config["Seed:AdminEmail"];
        var adminPassword = config["Seed:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword)
            && !await db.Users.AnyAsync(u => u.Role == Roles.Admin))
        {
            db.Users.Add(new AppUser(adminEmail, hasher.Hash(adminPassword), Roles.Admin));
        }

        if (!await db.Products.AnyAsync())
        {
            db.Products.AddRange(
                new Product("KB-01", "Mekanisk tastatur", 799m, 25),
                new Product("MS-02", "Trådløs mus", 349m, 40),
                new Product("MN-27", "27\" skærm", 2199m, 8),
                new Product("HS-05", "Headset med mikrofon", 599m, 15));
        }

        await db.SaveChangesAsync();
    }
}
