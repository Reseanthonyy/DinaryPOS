namespace DinaryPOS.Domain.Purchases;

public readonly record struct PurchaseLineAmounts(
    decimal NormalizedQuantity,
    decimal NormalizedBonusQuantity,
    decimal TotalReceivedQuantity,
    decimal NormalizedUnitCost,
    decimal Subtotal,
    decimal EffectiveUnitCost,
    decimal NormalizedSalePrice);

/// <summary>
/// Single source of truth for purchase line totals, bonus cost proration,
/// quick tax additions (+8% IEPS / +16% IVA / custom %), and weighted-average cost updates.
/// </summary>
public static class PurchasePricingCalculator
{
    public static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal RoundQuantity(decimal value)
        => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static PurchaseLineAmounts CalculateLine(
        decimal quantity,
        decimal bonusQuantity,
        decimal unitCost,
        bool prorateBonusIntoCost,
        decimal salePrice)
    {
        var normQty = RoundQuantity(quantity);
        var normBonus = RoundQuantity(bonusQuantity);
        var totalReceived = RoundQuantity(normQty + normBonus);
        var normCost = RoundCurrency(unitCost);
        var normSale = RoundCurrency(salePrice);
        var subtotal = RoundCurrency(normQty * normCost);

        var effectiveUnitCost = normBonus > 0m && prorateBonusIntoCost && totalReceived > 0m
            ? RoundCurrency(subtotal / totalReceived)
            : normCost;

        return new PurchaseLineAmounts(
            normQty,
            normBonus,
            totalReceived,
            normCost,
            subtotal,
            effectiveUnitCost,
            normSale);
    }

    public static decimal ApplyTaxPercentage(decimal unitCost, decimal taxPercent)
    {
        if (unitCost <= 0m)
        {
            return 0m;
        }

        if (taxPercent <= 0m)
        {
            return RoundCurrency(unitCost);
        }

        return RoundCurrency(unitCost * (1m + (taxPercent / 100m)));
    }

    public static decimal CalculateWeightedAverageCost(
        decimal previousStock,
        decimal? previousPurchasePrice,
        decimal receivedQuantity,
        decimal effectiveUnitCost,
        bool averagePurchasePrice)
    {
        var targetCost = RoundCurrency(effectiveUnitCost);
        if (!averagePurchasePrice || previousStock <= 0m || !previousPurchasePrice.HasValue || receivedQuantity <= 0m)
        {
            return targetCost;
        }

        var prevValue = previousStock * previousPurchasePrice.Value;
        var incomingValue = receivedQuantity * targetCost;
        return RoundCurrency((prevValue + incomingValue) / (previousStock + receivedQuantity));
    }
}
