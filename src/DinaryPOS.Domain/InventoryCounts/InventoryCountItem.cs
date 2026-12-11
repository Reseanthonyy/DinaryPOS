using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.InventoryCounts;

public sealed class InventoryCountItem : Entity
{
    private InventoryCountItem()
    {
    }

    public Guid InventoryCountId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public string? BarcodeSnapshot { get; private set; }

    public string? SupplierNameSnapshot { get; private set; }

    public string UnitSymbol { get; private set; } = "pz";

    public decimal PreviousStockSnapshot { get; private set; }

    public decimal CountedQuantity { get; private set; }

    public decimal Difference { get; private set; }

    public decimal? UnitCostSnapshot { get; private set; }

    public decimal CostDifference { get; private set; }

    internal static Result<InventoryCountItem> Create(Guid inventoryCountId, InventoryCountItemDraft draft)
    {
        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<InventoryCountItem>(
                DomainError.Validation("InventoryCountItem.MissingProduct", "El producto del conteo es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(draft.ProductName))
        {
            return Result.Failure<InventoryCountItem>(
                DomainError.Validation("InventoryCountItem.EmptyName", "El nombre del producto es obligatorio."));
        }

        if (draft.CountedQuantity < 0m)
        {
            return Result.Failure<InventoryCountItem>(
                DomainError.Validation(
                    "InventoryCountItem.NegativeCount",
                    "El conteo físico no puede ser negativo."));
        }

        var normalizedPrevious = RoundQuantity(draft.PreviousStockSnapshot);
        var normalizedCounted = RoundQuantity(draft.CountedQuantity);
        var normalizedCost = draft.UnitCostSnapshot.HasValue
            ? RoundCurrency(draft.UnitCostSnapshot.Value)
            : (decimal?)null;

        var difference = RoundQuantity(normalizedCounted - normalizedPrevious);
        var costDifference = normalizedCost.HasValue
            ? RoundCurrency(difference * normalizedCost.Value)
            : 0m;

        var item = new InventoryCountItem
        {
            InventoryCountId = inventoryCountId,
            ProductId = draft.ProductId,
            ProductName = draft.ProductName.Trim(),
            BarcodeSnapshot = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim(),
            SupplierNameSnapshot = string.IsNullOrWhiteSpace(draft.SupplierNameSnapshot) ? null : draft.SupplierNameSnapshot.Trim(),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            PreviousStockSnapshot = normalizedPrevious,
            CountedQuantity = normalizedCounted,
            Difference = difference,
            UnitCostSnapshot = normalizedCost,
            CostDifference = costDifference,
        };

        return Result.Success(item);
    }

    public void ApplyCompletionSnapshot(decimal currentStockAtCompletion, decimal? unitCost)
    {
        PreviousStockSnapshot = RoundQuantity(currentStockAtCompletion);
        UnitCostSnapshot = unitCost.HasValue ? RoundCurrency(unitCost.Value) : null;
        Difference = RoundQuantity(CountedQuantity - PreviousStockSnapshot);
        CostDifference = UnitCostSnapshot.HasValue
            ? RoundCurrency(Difference * UnitCostSnapshot.Value)
            : 0m;
    }

    internal static decimal RoundQuantity(decimal value)
        => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    internal static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed record InventoryCountItemDraft(
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal PreviousStockSnapshot,
    decimal CountedQuantity,
    decimal? UnitCostSnapshot);
