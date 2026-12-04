using FluentValidation;
using LagerFlow.Api.Extensions;
using LagerFlow.Application.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Attributes;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace LagerFlow.Api.Controllers;

/// <summary>
/// Read side is exposed as OData so clients can do things like
/// /odata/Products?$filter=StockQuantity lt 10&amp;$orderby=Name.
/// Writes go through the normal REST endpoints below so validation
/// and domain rules always run.
/// </summary>
[Authorize(Policy = Policies.DashboardView)] // staff only: locations, reorder points, exact stock
public class ProductsODataController(ProductService products) : ODataController
{
    [HttpGet("odata/Products")]
    [EnableQuery(PageSize = 50, MaxExpansionDepth = 0)]
    public IQueryable<ProductDto> Get() => products.Query();
}

// Without this, OData's naming convention also maps this controller (named
// "Products", like the entity set) onto /odata/Products and steals the request.
[ODataIgnored]
[ApiController]
[Route("api/products")]
public class ProductsController(ProductService products, StockHistoryService history) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [Authorize(Policy = Policies.DashboardView)]
    public async Task<ActionResult<ProductDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await products.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = Policies.CatalogManage)]
    public async Task<ActionResult<ProductDto>> Create(
        CreateProductRequest req, IValidator<CreateProductRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        var created = await products.CreateAsync(req, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.CatalogManage)]
    public async Task<ActionResult<ProductDto>> Update(
        Guid id, UpdateProductRequest req, IValidator<UpdateProductRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(req, ct);
        return Ok(await products.UpdateAsync(id, req, ct));
    }

    [HttpGet("{id:guid}/movements")]
    [Authorize(Policy = Policies.StockManage)]
    public async Task<ActionResult<IReadOnlyList<StockMovementDto>>> Movements(
        Guid id, [FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok(await history.GetAsync(id, take, ct));

    public record RestockRequest(int Quantity);

    [HttpPost("{id:guid}/restock")]
    [Authorize(Policy = Policies.StockManage)]
    public async Task<ActionResult<ProductDto>> Restock(Guid id, RestockRequest req, CancellationToken ct) =>
        Ok(await products.RestockAsync(id, req.Quantity, ct));
}

/// <summary>The customer-facing catalogue. Any signed-in user; see ShopProductDto for what is left out.</summary>
[ODataIgnored]
[ApiController]
[Route("api/shop/products")]
public class ShopController(ProductService products) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ShopProductDto>>> Get(CancellationToken ct) =>
        Ok(await products.ShopAsync(ct));
}
