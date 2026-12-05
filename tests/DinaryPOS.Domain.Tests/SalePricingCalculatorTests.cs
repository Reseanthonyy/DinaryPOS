using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class SalePricingCalculatorTests
{
    [Fact]
    public void CalculateLine_WithBulkQuantityDiscountAndTax_ShouldRoundAwayFromZero()
    {
        // 0.33333 -> 0.3333; 0.3333 * $45.00 = 14.9985 -> $15.00
        var amounts = SalePricingCalculator.CalculateLine(
            quantity: 0.33333m,
            unitPrice: 45m,
            discountPercent: 10m,
            taxRate: 16m);

        Assert.Equal(0.3333m, amounts.NormalizedQuantity);
        Assert.Equal(15.00m, amounts.GrossSubtotal);
        Assert.Equal(1.50m, amounts.DiscountAmount);
        Assert.Equal(13.50m, amounts.Subtotal);
        Assert.Equal(2.16m, amounts.TaxAmount);
        Assert.Equal(15.66m, amounts.LineTotal);
    }

    [Fact]
    public void CalculateLine_WithFull100PercentDiscount_ShouldResultInZeroLineTotal()
    {
        var amounts = SalePricingCalculator.CalculateLine(
            quantity: 2m,
            unitPrice: 25m,
            discountPercent: 100m,
            taxRate: 16m);

        Assert.Equal(50m, amounts.GrossSubtotal);
        Assert.Equal(50m, amounts.DiscountAmount);
        Assert.Equal(0m, amounts.Subtotal);
        Assert.Equal(0m, amounts.TaxAmount);
        Assert.Equal(0m, amounts.LineTotal);
    }

    [Fact]
    public void CalculateTicketDiscountAndCommission_ShouldClampDiscountAndApplyCommissionAfterDiscount()
    {
        // Fixed discount above lines total clamps cleanly to lines total
        var clampedDiscount = SalePricingCalculator.CalculateTicketDiscount(linesTotal: 80m, discountValue: 120m, isPercent: false);
        Assert.Equal(80m, clampedDiscount);

        // 15% discount on $200 = $30 -> net base $170 -> 4% bank commission = $6.80 -> Total with $12 tip = $188.80
        var discount = SalePricingCalculator.CalculateTicketDiscount(linesTotal: 200m, discountValue: 15m, isPercent: true);
        var commission = SalePricingCalculator.CalculateBankCommission(linesTotal: 200m, appliedTicketDiscount: discount, commissionValue: 4m, isPercent: true);
        var total = SalePricingCalculator.CalculateTicketTotal(linesTotal: 200m, appliedTicketDiscount: discount, tipAmount: 12m, bankCommissionAmount: commission);

        Assert.Equal(30m, discount);
        Assert.Equal(6.80m, commission);
        Assert.Equal(188.80m, total);
    }
}
