namespace DinaryPOS.Domain.Sales;

public readonly record struct SaleLineAmounts(
    decimal NormalizedQuantity,
    decimal NormalizedUnitPrice,
    decimal GrossSubtotal,
    decimal? DiscountPercent,
    decimal DiscountAmount,
    decimal Subtotal,
    decimal? TaxRate,
    decimal TaxAmount,
    decimal LineTotal);

/// <summary>
/// Single source of truth for point-of-sale line pricing, discount, and tax calculations.
/// Shared by both the domain aggregate (<see cref="Sale"/>) and live UI cart previews.
/// </summary>
public static class SalePricingCalculator
{
    public static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal RoundQuantity(decimal value)
        => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static SaleLineAmounts CalculateLine(
        decimal quantity,
        decimal unitPrice,
        decimal? discountPercent,
        decimal? taxRate)
    {
        var normalizedQty = RoundQuantity(quantity);
        var normalizedUnitPrice = RoundCurrency(unitPrice);
        var grossSubtotal = RoundCurrency(normalizedQty * normalizedUnitPrice);

        var appliedDiscountPercent = discountPercent is > 0m
            ? Math.Round(discountPercent.Value, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var discountAmount = appliedDiscountPercent.HasValue
            ? RoundCurrency(grossSubtotal * (appliedDiscountPercent.Value / 100m))
            : 0m;
        var subtotal = RoundCurrency(Math.Max(0m, grossSubtotal - discountAmount));

        var appliedTaxRate = taxRate is > 0m
            ? Math.Round(taxRate.Value, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var taxAmount = appliedTaxRate.HasValue
            ? RoundCurrency(subtotal * (appliedTaxRate.Value / 100m))
            : 0m;
        var lineTotal = RoundCurrency(subtotal + taxAmount);

        return new SaleLineAmounts(
            normalizedQty,
            normalizedUnitPrice,
            grossSubtotal,
            appliedDiscountPercent,
            discountAmount,
            subtotal,
            appliedTaxRate,
            taxAmount,
            lineTotal);
    }
}
