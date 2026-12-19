using DinaryPOS.Domain.Quotations;
using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class QuotationDomainTests
{
    [Fact]
    public void Create_WithDiscountAndTax_MatchesSalePricingCalculator()
    {
        var now = new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
        var productId = Guid.CreateVersion7();

        var result = Quotation.Create(
            folio: 7,
            utcNow: now,
            itemDrafts:
            [
                new QuotationItemDraft(
                    ProductId: productId,
                    ProductNameSnapshot: "Huevo rojo",
                    BarcodeSnapshot: "75010002",
                    UnitSymbolSnapshot: "kg",
                    Quantity: 1.5m,
                    UnitPriceSnapshot: 50m,
                    CustomUnitPrice: null,
                    AppliedWholesale: false,
                    TaxRate: 16m,
                    DiscountPercent: 10m),
            ],
            customerId: null,
            customerNameSnapshot: null,
            notes: "  Entregar tarde  ",
            userId: null,
            userNameSnapshot: "Ana");

        Assert.True(result.IsSuccess);
        var quotation = result.Value;
        Assert.Equal("#COT0007", quotation.FolioDisplay);
        Assert.Equal(QuotationStatus.Pending, quotation.Status);
        Assert.Equal("Entregar tarde", quotation.Notes);

        var expected = SalePricingCalculator.CalculateLine(1.5m, 50m, 10m, 16m);
        Assert.Equal(expected.Subtotal, quotation.Subtotal);
        Assert.Equal(expected.DiscountAmount, quotation.DiscountTotal);
        Assert.Equal(expected.TaxAmount, quotation.TaxTotal);
        Assert.Equal(expected.LineTotal, quotation.Total);
    }

    [Fact]
    public void UpdateAndMarkCompleted_EnforceLifecycleRules()
    {
        var now = DateTimeOffset.UtcNow;
        var created = Quotation.Create(
            folio: 1,
            utcNow: now,
            itemDrafts:
            [
                new QuotationItemDraft(Guid.CreateVersion7(), "Tortillas", null, "kg", 2m, 24m, null, false, null, null),
            ]);
        Assert.True(created.IsSuccess);
        var quotation = created.Value;

        var updateOk = quotation.Update(
            now.AddMinutes(5),
            [
                new QuotationItemDraft(Guid.CreateVersion7(), "Tortillas", null, "kg", 3m, 24m, 22m, true, null, null),
            ],
            notes: "Precio especial");
        Assert.True(updateOk.IsSuccess);
        Assert.Equal(66m, quotation.Total);
        Assert.False(Assert.Single(quotation.Items).AppliedWholesale);

        var saleId = Guid.CreateVersion7();
        var completeOk = quotation.MarkCompleted(saleId, "#000010", now.AddMinutes(10));
        Assert.True(completeOk.IsSuccess);
        Assert.Equal(QuotationStatus.Completed, quotation.Status);
        Assert.Equal(saleId, quotation.ConvertedSaleId);
        Assert.Equal("#000010", quotation.ConvertedSaleFolioSnapshot);

        var completeAgain = quotation.MarkCompleted(Guid.CreateVersion7(), "#000011", now.AddMinutes(11));
        Assert.True(completeAgain.IsFailure);

        var updateAfterComplete = quotation.Update(
            now.AddMinutes(12),
            [
                new QuotationItemDraft(Guid.CreateVersion7(), "Otro", null, "pz", 1m, 10m, null, false, null, null),
            ]);
        Assert.True(updateAfterComplete.IsFailure);
    }
}
