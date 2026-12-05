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
/// Single source of truth for point-of-sale line and ticket pricing, discount, tax, and commission calculations.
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

    public static decimal CalculateTicketDiscount(
        decimal linesTotal,
        decimal discountValue,
        bool isPercent)
    {
        if (discountValue <= 0m || linesTotal <= 0m)
        {
            return 0m;
        }

        var raw = isPercent
            ? RoundCurrency(linesTotal * (discountValue / 100m))
            : RoundCurrency(discountValue);

        return Math.Min(raw, linesTotal);
    }

    public static decimal CalculateBankCommission(
        decimal linesTotal,
        decimal appliedTicketDiscount,
        decimal commissionValue,
        bool isPercent)
    {
        if (commissionValue <= 0m)
        {
            return 0m;
        }

        var baseAmount = Math.Max(0m, linesTotal - appliedTicketDiscount);
        return isPercent
            ? RoundCurrency(baseAmount * (commissionValue / 100m))
            : RoundCurrency(commissionValue);
    }

    public static decimal CalculateTicketTotal(
        decimal linesTotal,
        decimal appliedTicketDiscount,
        decimal tipAmount,
        decimal bankCommissionAmount)
        => RoundCurrency(Math.Max(
            0m,
            linesTotal - appliedTicketDiscount + RoundCurrency(tipAmount) + RoundCurrency(bankCommissionAmount)));
}
