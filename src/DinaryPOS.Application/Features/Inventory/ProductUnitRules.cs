namespace DinaryPOS.Application.Features.Inventory;

/// <summary>
/// Shared unit-of-measure classification helpers across sales, purchases, and physical counts.
/// </summary>
public static class ProductUnitRules
{
    private static readonly HashSet<string> BulkUnitSymbols = new(StringComparer.OrdinalIgnoreCase)
    {
        "kg", "g", "l", "ml", "m",
    };

    public static bool IsBulkSymbol(string? unitSymbol)
        => !string.IsNullOrWhiteSpace(unitSymbol) && BulkUnitSymbols.Contains(unitSymbol.Trim());
}
