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
}
