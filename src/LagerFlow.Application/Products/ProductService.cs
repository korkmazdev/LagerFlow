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
}

public record CreateProductRequest(string Sku, string Name, decimal Price, int InitialStock);

public record UpdateProductRequest(string Name, decimal Price);

public class CreateProductValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(32).Matches("^[A-Za-z0-9-]+$")
            .WithMessage("SKU may only contain letters, digits and '-'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).LessThan(1_000_000);
        RuleFor(x => x.InitialStock).GreaterThanOrEqualTo(0);
    }
}

public class UpdateProductValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).LessThan(1_000_000);
    }
}

public class ProductService(IAppDbContext db)
{
    public IQueryable<ProductDto> Query() =>
        db.Products.AsNoTracking()
            .Select(p => new ProductDto
            {
                Id = p.Id, Sku = p.Sku, Name = p.Name, Price = p.Price, StockQuantity = p.StockQuantity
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

        var product = new Product(req.Sku, req.Name, req.Price, req.InitialStock);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return ToDto(product);
    }

    public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest req, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        product.Rename(req.Name);
        product.ChangePrice(req.Price);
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
        Id = p.Id, Sku = p.Sku, Name = p.Name, Price = p.Price, StockQuantity = p.StockQuantity
    };
}
