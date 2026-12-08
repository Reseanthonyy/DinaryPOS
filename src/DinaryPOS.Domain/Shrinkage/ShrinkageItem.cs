using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Shrinkage;

public sealed class ShrinkageItem : Entity
{
    private ShrinkageItem()
    {
    }

    public Guid ShrinkageId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public string? BarcodeSnapshot { get; private set; }

    public string? SupplierNameSnapshot { get; private set; }

    public string UnitSymbol { get; private set; } = "pz";

    public decimal Quantity { get; private set; }

    public decimal UnitCostSnapshot { get; private set; }

    public decimal UnitSalePriceSnapshot { get; private set; }

    public decimal TotalCostLoss { get; private set; }

    public decimal TotalSaleValueLoss { get; private set; }

    public decimal? PreviousStockSnapshot { get; private set; }

    public decimal? ActualStockDeducted { get; private set; }

    internal static Result<ShrinkageItem> Create(Guid shrinkageId, ShrinkageItemDraft draft)
    {
        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.MissingProduct", "El producto de la partida es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(draft.ProductName))
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.EmptyName", "El nombre del producto es obligatorio."));
        }

        var normalizedQty = ShrinkageStockCalculator.RoundQuantity(draft.Quantity);
        if (normalizedQty <= 0m)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.InvalidQuantity", "La cantidad de merma debe ser mayor a cero."));
        }

        if (draft.UnitCost < 0m || draft.UnitSalePrice < 0m)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.InvalidPrice", "El costo o precio de referencia no puede ser negativo."));
        }

        var unitCost = ShrinkageStockCalculator.RoundCurrency(draft.UnitCost);
        var unitSalePrice = ShrinkageStockCalculator.RoundCurrency(draft.UnitSalePrice);

        var item = new ShrinkageItem
        {
            ShrinkageId = shrinkageId,
            ProductId = draft.ProductId,
            ProductName = draft.ProductName.Trim(),
            BarcodeSnapshot = NormalizeOptional(draft.BarcodeSnapshot),
            SupplierNameSnapshot = NormalizeOptional(draft.SupplierNameSnapshot),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            Quantity = normalizedQty,
            UnitCostSnapshot = unitCost,
            UnitSalePriceSnapshot = unitSalePrice,
            TotalCostLoss = ShrinkageStockCalculator.RoundCurrency(normalizedQty * unitCost),
            TotalSaleValueLoss = ShrinkageStockCalculator.RoundCurrency(normalizedQty * unitSalePrice),
        };

        return Result.Success(item);
    }

    public void ApplyCompletionSnapshot(
        decimal previousStock,
        decimal actualStockDeducted,
        decimal unitCost,
        decimal unitSalePrice)
    {
        var normalizedCost = ShrinkageStockCalculator.RoundCurrency(Math.Max(0m, unitCost));
        var normalizedSalePrice = ShrinkageStockCalculator.RoundCurrency(Math.Max(0m, unitSalePrice));

        PreviousStockSnapshot = ShrinkageStockCalculator.RoundQuantity(previousStock);
        ActualStockDeducted = ShrinkageStockCalculator.RoundQuantity(Math.Max(0m, actualStockDeducted));
        UnitCostSnapshot = normalizedCost;
        UnitSalePriceSnapshot = normalizedSalePrice;
        TotalCostLoss = ShrinkageStockCalculator.RoundCurrency(Quantity * normalizedCost);
        TotalSaleValueLoss = ShrinkageStockCalculator.RoundCurrency(Quantity * normalizedSalePrice);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ShrinkageItemDraft(
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitCost,
    decimal UnitSalePrice);
