// A tiny stand-in for an external ERP system, so the integration worker has
// something realistic to talk to. It is deliberately a bit unreliable:
//  - ~20% of requests fail with 503 (to exercise retries)
//  - it keeps returning orders until they are acknowledged (at-least-once delivery)
// Not part of the product, only used for local dev / demo.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var apiKey = builder.Configuration["Erp:ApiKey"]
    ?? throw new InvalidOperationException("Erp:ApiKey is not configured.");
var failureRate = builder.Configuration.GetValue("Erp:FailureRate", 0.2);

var orders = new ConcurrentDictionary<string, ErpOrder>();
var skus = new[] { "KB-01", "MS-02", "MN-27", "HS-05" };
var counter = 1000;

// generate a new order every 15 seconds
_ = Task.Run(async () =>
{
    while (true)
    {
        var id = $"ERP-{Interlocked.Increment(ref counter)}";
        var lines = Enumerable.Range(0, Random.Shared.Next(1, 3))
            .Select(_ => new ErpOrderLine(skus[Random.Shared.Next(skus.Length)], Random.Shared.Next(1, 4)))
            .ToList();
        orders[id] = new ErpOrder(id, $"kunde{Random.Shared.Next(1, 20)}@example.dk", lines);
        await Task.Delay(TimeSpan.FromSeconds(15));
    }
});

app.Use(async (ctx, next) =>
{
    var provided = ctx.Request.Headers["X-Api-Key"].ToString();
    // constant-time compare, so the key can't be guessed byte by byte from response timing
    if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(apiKey)))
    {
        ctx.Response.StatusCode = 401;
        return;
    }

    if (Random.Shared.NextDouble() < failureRate)
    {
        ctx.Response.StatusCode = 503;
        return;
    }

    await next();
});

app.MapGet("/orders/pending", () => orders.Values.OrderBy(o => o.OrderNumber).Take(20));

app.MapPost("/orders/{id}/ack", (string id) =>
    orders.TryRemove(id, out _) ? Results.NoContent() : Results.NotFound());

app.Run();

record ErpOrderLine(string Sku, int Quantity);
record ErpOrder(string OrderNumber, string CustomerEmail, List<ErpOrderLine> Lines);
