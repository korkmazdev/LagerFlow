using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;

namespace LagerFlow.Worker.Erp;

public class ErpOptions
{
    public const string SectionName = "Erp";

    [Required, Url] public string BaseUrl { get; init; } = null!;
    [Required, MinLength(16)] public string ApiKey { get; init; } = null!;
    [Range(5, 3600)] public int PollIntervalSeconds { get; init; } = 30;
}

public record ErpOrderLine(string Sku, int Quantity);
public record ErpOrder(string OrderNumber, string CustomerEmail, List<ErpOrderLine> Lines);

/// <summary>
/// Typed HttpClient for the ERP. Retries / timeouts / circuit breaker are
/// configured in Program.cs with the standard resilience handler, so this
/// class only cares about the happy path.
/// </summary>
public class ErpClient(HttpClient http)
{
    public async Task<IReadOnlyList<ErpOrder>> GetPendingOrdersAsync(CancellationToken ct) =>
        await http.GetFromJsonAsync<List<ErpOrder>>("orders/pending", ct) ?? [];

    public async Task AcknowledgeAsync(string orderNumber, CancellationToken ct)
    {
        var response = await http.PostAsync($"orders/{Uri.EscapeDataString(orderNumber)}/ack", null, ct);

        // 404 = already acked (e.g. we crashed after ack last time). That's fine.
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
            response.EnsureSuccessStatusCode();
    }
}
