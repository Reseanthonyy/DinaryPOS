using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Shrinkages;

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

    public decimal UnitSalePriceSnapshot { get; private set; }

    public decimal? UnitCostSnapshot { get; private set; }

    public decimal LineTotalCost { get; private set; }

    internal static Result<ShrinkageItem> Create(Guid shrinkageId, ShrinkageItemDraft draft)
    {
        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.MissingProduct", "El producto de la merma es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(draft.ProductName))
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation("ShrinkageItem.EmptyName", "El nombre del producto es obligatorio."));
        }

        if (draft.Quantity <= 0m)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation(
                    "ShrinkageItem.InvalidQuantity",
                    "La cantidad de merma debe ser mayor a cero."));
        }

        if (draft.UnitSalePriceSnapshot < 0m)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation(
                    "ShrinkageItem.InvalidSalePrice",
                    "El precio de venta no puede ser negativo."));
        }

        if (draft.UnitCostSnapshot is < 0m)
        {
            return Result.Failure<ShrinkageItem>(
                DomainError.Validation(
                    "ShrinkageItem.InvalidCost",
                    "El costo unitario no puede ser negativo."));
        }

        var normalizedQty = RoundQuantity(draft.Quantity);
        var normalizedSalePrice = RoundCurrency(draft.UnitSalePriceSnapshot);
        var normalizedCost = NormalizeCost(draft.UnitCostSnapshot);
        var lineTotalCost = normalizedCost.HasValue
            ? RoundCurrency(normalizedQty * normalizedCost.Value)
            : 0m;

        var item = new ShrinkageItem
        {
            ShrinkageId = shrinkageId,
            ProductId = draft.ProductId,
            ProductName = draft.ProductName.Trim(),
            BarcodeSnapshot = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim(),
            SupplierNameSnapshot = string.IsNullOrWhiteSpace(draft.SupplierNameSnapshot) ? null : draft.SupplierNameSnapshot.Trim(),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            Quantity = normalizedQty,
            UnitSalePriceSnapshot = normalizedSalePrice,
            UnitCostSnapshot = normalizedCost,
            LineTotalCost = lineTotalCost,
        };

        return Result.Success(item);
    }

    public void ApplyCompletionSnapshot(decimal unitSalePrice, decimal? unitCost)
    {
        UnitSalePriceSnapshot = unitSalePrice >= 0m ? RoundCurrency(unitSalePrice) : 0m;
        UnitCostSnapshot = NormalizeCost(unitCost);
        LineTotalCost = UnitCostSnapshot.HasValue
            ? RoundCurrency(Quantity * UnitCostSnapshot.Value)
            : 0m;
    }

    public static decimal? NormalizeCost(decimal? unitCost)
        => unitCost is > 0m ? RoundCurrency(unitCost.Value) : null;

    public static decimal RoundQuantity(decimal value)
        => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed record ShrinkageItemDraft(
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitSalePriceSnapshot,
    decimal? UnitCostSnapshot);
