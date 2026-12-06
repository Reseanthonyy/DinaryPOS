using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Purchases;

public sealed class PurchaseItem : Entity
{
    private PurchaseItem()
    {
    }

    public Guid PurchaseId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public string? BarcodeSnapshot { get; private set; }

    public string UnitSymbol { get; private set; } = "pz";

    public decimal Quantity { get; private set; }

    public decimal BonusQuantity { get; private set; }

    public bool ProrateBonusIntoCost { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal EffectiveUnitCost { get; private set; }

    public decimal SalePrice { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal? PreviousStockSnapshot { get; private set; }

    public decimal? PreviousPurchasePriceSnapshot { get; private set; }

    public decimal? AppliedPurchasePrice { get; private set; }

    public decimal TotalReceivedQuantity => PurchasePricingCalculator.RoundQuantity(Quantity + BonusQuantity);

    internal static Result<PurchaseItem> Create(Guid purchaseId, PurchaseItemDraft draft)
    {
        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<PurchaseItem>(
                DomainError.Validation("PurchaseItem.MissingProduct", "El producto de la partida es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(draft.ProductName))
        {
            return Result.Failure<PurchaseItem>(
                DomainError.Validation("PurchaseItem.EmptyName", "El nombre del producto es obligatorio."));
        }

        if (draft.Quantity < 0m || draft.BonusQuantity < 0m || (draft.Quantity + draft.BonusQuantity) <= 0m)
        {
            return Result.Failure<PurchaseItem>(
                DomainError.Validation(
                    "PurchaseItem.InvalidQuantity",
                    "La cantidad comprada o de regalo debe ser mayor a cero y no puede ser negativa."));
        }

        if (draft.UnitCost < 0m)
        {
            return Result.Failure<PurchaseItem>(
                DomainError.Validation("PurchaseItem.InvalidUnitCost", "El precio de compra no puede ser negativo."));
        }

        if (draft.SalePrice < 0m)
        {
            return Result.Failure<PurchaseItem>(
                DomainError.Validation("PurchaseItem.InvalidSalePrice", "El precio de venta no puede ser negativo."));
        }

        var amounts = PurchasePricingCalculator.CalculateLine(
            draft.Quantity,
            draft.BonusQuantity,
            draft.UnitCost,
            draft.ProrateBonusIntoCost,
            draft.SalePrice);

        var item = new PurchaseItem
        {
            PurchaseId = purchaseId,
            ProductId = draft.ProductId,
            ProductName = draft.ProductName.Trim(),
            BarcodeSnapshot = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim(),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            Quantity = amounts.NormalizedQuantity,
            BonusQuantity = amounts.NormalizedBonusQuantity,
            ProrateBonusIntoCost = draft.ProrateBonusIntoCost,
            UnitCost = amounts.NormalizedUnitCost,
            EffectiveUnitCost = amounts.EffectiveUnitCost,
            SalePrice = amounts.NormalizedSalePrice,
            Subtotal = amounts.Subtotal,
        };

        return Result.Success(item);
    }

    public void RecordReceiptSnapshots(
        decimal previousStock,
        decimal? previousPurchasePrice,
        decimal appliedPurchasePrice)
    {
        PreviousStockSnapshot = PurchasePricingCalculator.RoundQuantity(previousStock);
        PreviousPurchasePriceSnapshot = previousPurchasePrice.HasValue
            ? PurchasePricingCalculator.RoundCurrency(previousPurchasePrice.Value)
            : null;
        AppliedPurchasePrice = PurchasePricingCalculator.RoundCurrency(appliedPurchasePrice);
    }
}

public sealed record PurchaseItemDraft(
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal BonusQuantity,
    bool ProrateBonusIntoCost,
    decimal UnitCost,
    decimal SalePrice);
