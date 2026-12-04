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

        await SeedCatalogueAsync(db);
        await db.SaveChangesAsync();
    }

    private record SeedProduct(string Sku, string Name, decimal Price, int Stock, string Category, string Location, int ReorderPoint, string Description);

    // A believable small IT-accessories warehouse. Locations follow aisle-rack-shelf,
    // grouped by category the way a real warehouse would slot them.
    private static readonly SeedProduct[] Catalogue =
    [
        new("KB-01", "Mekanisk tastatur", 799m, 25, ProductCategory.Keyboards, "A-01-1", 10, "Fuldstørrelse, brune switches, dansk layout."),
        new("KB-03", "Kompakt trådløst tastatur", 499m, 34, ProductCategory.Keyboards, "A-01-2", 10, "75 % layout, Bluetooth og USB-modtager."),
        new("KB-07", "Ergonomisk splittastatur", 1299m, 9, ProductCategory.Keyboards, "A-01-3", 5, "Delt design der aflaster skuldre og håndled."),
        new("MS-02", "Trådløs mus", 349m, 40, ProductCategory.Mice, "A-02-1", 15, "Lydløse klik, op til 18 måneders batteritid."),
        new("MS-04", "Vertikal ergonomisk mus", 449m, 22, ProductCategory.Mice, "A-02-2", 8, "Naturligt håndgreb mod museskulder."),
        new("MS-09", "Musemåtte XL", 149m, 60, ProductCategory.Mice, "A-02-3", 20, "90 × 40 cm, syede kanter."),
        new("MN-27", "27\" skærm", 2199m, 8, ProductCategory.Displays, "B-01-1", 4, "QHD IPS, 75 Hz, højdejusterbar fod."),
        new("MN-32", "32\" 4K-skærm", 3999m, 6, ProductCategory.Displays, "B-01-2", 3, "4K UHD, USB-C med 65 W opladning."),
        new("MN-24", "24\" kontorskærm", 1299m, 18, ProductCategory.Displays, "B-02-1", 6, "Full HD, flimmerfri, VESA-montering."),
        new("MA-01", "Skærmarm, dobbelt", 899m, 12, ProductCategory.Displays, "B-02-2", 5, "Gasfjeder, til to skærme op til 32\"."),
        new("HS-05", "Headset med mikrofon", 599m, 15, ProductCategory.Audio, "C-01-1", 8, "Støjreducerende mikrofon, Teams-certificeret."),
        new("HS-12", "Trådløst ANC-headset", 1499m, 11, ProductCategory.Audio, "C-01-2", 5, "Aktiv støjdæmpning og 30 timers batteri."),
        new("SP-02", "Konferencehøjttaler", 1099m, 7, ProductCategory.Audio, "C-02-1", 4, "360° mikrofon til mødelokaler op til 8 personer."),
        new("DK-01", "USB-C dockingstation", 1299m, 19, ProductCategory.Docking, "C-03-1", 6, "2 × HDMI, ethernet, 100 W gennemladning."),
        new("DK-04", "Rejsehub USB-C", 399m, 28, ProductCategory.Docking, "C-03-2", 10, "HDMI, USB-A og SD-kortlæser i lommeformat."),
        new("CB-01", "USB-C kabel 2 m", 129m, 120, ProductCategory.Cables, "D-01-1", 40, "USB 3.2, 100 W."),
        new("CB-03", "HDMI 2.1 kabel 2 m", 179m, 85, ProductCategory.Cables, "D-01-2", 30, "8K/60 Hz og 4K/120 Hz."),
        new("CB-08", "Netværkskabel Cat6 5 m", 89m, 3, ProductCategory.Cables, "D-01-3", 25, "Skærmet, snagless stik."),
        new("ST-01", "Ekstern SSD 1 TB", 899m, 16, ProductCategory.Storage, "D-02-1", 6, "Op til 1050 MB/s, USB-C."),
        new("ST-05", "USB-nøgle 128 GB", 149m, 0, ProductCategory.Storage, "D-02-2", 20, "USB 3.2, metalkabinet."),
        new("NW-01", "WiFi 6 router", 1199m, 10, ProductCategory.Networking, "D-03-1", 4, "Dual-band, op til 3000 Mbit/s."),
        new("NW-03", "8-ports switch", 349m, 14, ProductCategory.Networking, "D-03-2", 5, "Gigabit, ikke-administreret, metal.")
    ];

    private static async Task SeedCatalogueAsync(AppDbContext db)
    {
        var existing = await db.Products.ToDictionaryAsync(p => p.Sku);
        foreach (var s in Catalogue)
        {
            if (existing.TryGetValue(s.Sku, out var product))
            {
                // products from before categories/locations existed: fill in the new fields once
                if (product.Location is null)
                {
                    product.Categorize(s.Category);
                    product.MoveTo(s.Location);
                    product.SetReorderPoint(s.ReorderPoint);
                    product.Describe(s.Description);
                }
                continue;
            }
            db.Products.Add(new Product(s.Sku, s.Name, s.Price, s.Stock, s.Category, s.Location, s.ReorderPoint, s.Description));
        }
    }
}
