using FluentValidation;
using LagerFlow.Application.Abstractions;
using LagerFlow.Application.Common;
using LagerFlow.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Products;

// Init properties instead of a positional record: OData builds $filter/$select
// on top of Query(), and EF can only translate that through a member-init projection.
public record ProductDto
{
    public Guid Id { get; init; }
    public string Sku { get; init; } = null!;
    public string Name { get; init; } = null!;
    public decimal Price { get; init; }
    public int StockQuantity { get; init; }
    public string Category { get; init; } = null!;
    public string? Description { get; init; }
    public string? Location { get; init; }
    public int ReorderPoint { get; init; }
}

public record CreateProductRequest(
    string Sku, string Name, decimal Price, int InitialStock,
    string Category = ProductCategory.Other, string? Location = null, int ReorderPoint = Product.LowStockThreshold,
    string? Description = null);

/// <summary>Null fields are left unchanged, so older clients that only send name + price keep working.</summary>
public record UpdateProductRequest(
    string Name, decimal Price, string? Category = null, string? Location = null, int? ReorderPoint = null,
    string? Description = null);

public class CreateProductValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9-]+$")
            .WithMessage("SKU may only contain letters, digits and '-'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).LessThan(1_000_000);
        RuleFor(x => x.InitialStock).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Category).Must(ProductCategory.IsValid).WithMessage("Unknown category.");
        RuleFor(x => x.Location).Matches(@"^[A-Za-z]-\d{2}-\d$").When(x => !string.IsNullOrEmpty(x.Location))
            .WithMessage("Location must look like A-03-2 (aisle-rack-shelf).");
        RuleFor(x => x.ReorderPoint).InclusiveBetween(0, 100_000);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

public class UpdateProductValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).LessThan(1_000_000);
        RuleFor(x => x.Category!).Must(ProductCategory.IsValid).When(x => x.Category is not null).WithMessage("Unknown category.");
        RuleFor(x => x.Location).Matches(@"^[A-Za-z]-\d{2}-\d$").When(x => !string.IsNullOrEmpty(x.Location))
            .WithMessage("Location must look like A-03-2 (aisle-rack-shelf).");
        RuleFor(x => x.ReorderPoint).InclusiveBetween(0, 100_000).When(x => x.ReorderPoint is not null);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

/// <summary>
/// What a customer gets to see. Shelf locations, reorder points and exact stock are internal
/// (they tell a competitor how much we sell), so the shop only learns "in stock" and, when
/// it's nearly gone, how many are left.
/// </summary>
public record ShopProductDto(
    Guid Id, string Sku, string Name, decimal Price, string Category, string? Description, bool InStock, int? FewLeft);

public class ProductService(IAppDbContext db)
{
    public const int FewLeftThreshold = 5;

    public async Task<IReadOnlyList<ShopProductDto>> ShopAsync(CancellationToken ct) =>
        await db.Products.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new ShopProductDto(p.Id, p.Sku, p.Name, p.Price, p.Category, p.Description,
                p.StockQuantity > 0,
                p.StockQuantity > 0 && p.StockQuantity <= FewLeftThreshold ? p.StockQuantity : null))
            .ToListAsync(ct);

    public IQueryable<ProductDto> Query() =>
        db.Products.AsNoTracking()
            .Select(p => new ProductDto
            {
                Id = p.Id, Sku = p.Sku, Name = p.Name, Price = p.Price, StockQuantity = p.StockQuantity,
                Category = p.Category, Description = p.Description, Location = p.Location, ReorderPoint = p.ReorderPoint
            });

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Product", id);
        return ToDto(p);
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest req, CancellationToken ct)
    {
        var sku = req.Sku.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Sku == sku, ct))
            throw new ConflictException($"A product with SKU '{sku}' already exists.");

        var product = new Product(req.Sku, req.Name, req.Price, req.InitialStock,
            req.Category, req.Location, req.ReorderPoint, req.Description);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return ToDto(product);
    }

    public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest req, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        product.Rename(req.Name);
        product.ChangePrice(req.Price);
        if (req.Category is not null) product.Categorize(req.Category);
        if (req.Location is not null) product.MoveTo(req.Location); // "" clears it
        if (req.ReorderPoint is not null) product.SetReorderPoint(req.ReorderPoint.Value);
        if (req.Description is not null) product.Describe(req.Description);
        await db.SaveChangesAsync(ct);
        return ToDto(product);
    }

    public async Task<ProductDto> RestockAsync(Guid id, int quantity, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        product.Restock(quantity);
        await db.SaveChangesAsync(ct);
        return ToDto(product);
    }

    private static ProductDto ToDto(Product p) => new()
    {
        Id = p.Id, Sku = p.Sku, Name = p.Name, Price = p.Price, StockQuantity = p.StockQuantity,
        Category = p.Category, Description = p.Description, Location = p.Location, ReorderPoint = p.ReorderPoint
    };
}
