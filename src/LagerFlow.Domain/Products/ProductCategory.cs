namespace LagerFlow.Domain.Products;

/// <summary>
/// Fixed list on purpose: categories drive filters, icons and reports, so free text would
/// quickly turn into "Kabel", "Kabler" and "kabler ". Stored as a code, translated in the UI.
/// </summary>
public static class ProductCategory
{
    public const string Keyboards = "keyboards";
    public const string Mice = "mice";
    public const string Displays = "displays";
    public const string Audio = "audio";
    public const string Docking = "docking";
    public const string Cables = "cables";
    public const string Storage = "storage";
    public const string Networking = "networking";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
        [Keyboards, Mice, Displays, Audio, Docking, Cables, Storage, Networking, Other];

    public static bool IsValid(string code) => All.Contains(code);
}
