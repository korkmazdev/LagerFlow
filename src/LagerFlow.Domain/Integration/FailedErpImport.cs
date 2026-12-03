namespace LagerFlow.Domain.Integration;

/// <summary>
/// Dead-letter entry: an ERP order we could not import for a business reason
/// (out of stock, unknown SKU). It has been acked in the ERP so it doesn't block
/// the queue, and is kept here so an admin can fix the cause and retry it.
/// </summary>
public class FailedErpImport
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string ExternalId { get; private set; } = null!;

    // The order as we received it, so a retry doesn't need the ERP again.
    public string PayloadJson { get; private set; } = null!;

    public string Reason { get; private set; } = null!;
    public int Attempts { get; private set; }
    public DateTime FirstFailedAtUtc { get; private set; }
    public DateTime LastAttemptAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public FailedImportResolution? Resolution { get; private set; }

    public bool IsOpen => ResolvedAtUtc is null;

    private FailedErpImport() { } // EF

    public FailedErpImport(string externalId, string payloadJson, string reason, DateTime nowUtc)
    {
        ExternalId = externalId;
        PayloadJson = payloadJson;
        Reason = reason;
        Attempts = 1;
        FirstFailedAtUtc = LastAttemptAtUtc = nowUtc;
    }

    public void RegisterAttemptFailed(string reason, DateTime nowUtc)
    {
        Reason = reason;
        Attempts++;
        LastAttemptAtUtc = nowUtc;
    }

    public void MarkImported(DateTime nowUtc) => Resolve(FailedImportResolution.Imported, nowUtc);
    public void Dismiss(DateTime nowUtc) => Resolve(FailedImportResolution.Dismissed, nowUtc);

    private void Resolve(FailedImportResolution resolution, DateTime nowUtc)
    {
        ResolvedAtUtc = nowUtc;
        Resolution = resolution;
    }
}

public enum FailedImportResolution
{
    Imported = 0,
    Dismissed = 1
}
