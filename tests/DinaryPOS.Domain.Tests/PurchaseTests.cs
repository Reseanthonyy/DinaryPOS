using DinaryPOS.Domain.Purchases;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class PurchaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 19, 0, 0, TimeSpan.Zero);

    private static PurchaseItemDraft MakeDraft(
        string name = "Coca 3L",
        decimal qty = 4m,
        decimal bonus = 0m,
        bool prorate = true,
        decimal unitCost = 15m,
        decimal salePrice = 25m,
        Guid? productId = null)
        => new(
            ProductId: productId ?? Guid.CreateVersion7(),
            ProductName: name,
            BarcodeSnapshot: "7501001",
            UnitSymbol: "pz",
            Quantity: qty,
            BonusQuantity: bonus,
            ProrateBonusIntoCost: prorate,
            UnitCost: unitCost,
            SalePrice: salePrice);

    [Fact]
    public void Calculator_WithBonusAndProration_ShouldChargeOnlyPurchasedQtyAndProrateEffectiveCost()
    {
        // Buy 4 at $15 = $60 + 1 free bonus = 5 total received -> effective cost $60 / 5 = $12.00
        var prorated = PurchasePricingCalculator.CalculateLine(
            quantity: 4m,
            bonusQuantity: 1m,
            unitCost: 15m,
            prorateBonusIntoCost: true,
            salePrice: 25m);

        Assert.Equal(5m, prorated.TotalReceivedQuantity);
        Assert.Equal(60.00m, prorated.Subtotal);
        Assert.Equal(12.00m, prorated.EffectiveUnitCost);

        // Same line without proration keeps $15.00 unit cost
        var nonProrated = PurchasePricingCalculator.CalculateLine(
            quantity: 4m,
            bonusQuantity: 1m,
            unitCost: 15m,
            prorateBonusIntoCost: false,
            salePrice: 25m);

        Assert.Equal(5m, nonProrated.TotalReceivedQuantity);
        Assert.Equal(60.00m, nonProrated.Subtotal);
        Assert.Equal(15.00m, nonProrated.EffectiveUnitCost);
    }

    [Theory]
    [InlineData(10.0, 8.0, 10.80)]
    [InlineData(13.0, 8.0, 14.04)]
    [InlineData(100.0, 16.0, 116.00)]
    [InlineData(0.0, 16.0, 0.00)]
    public void Calculator_ApplyTaxPercentage_ShouldAddIepsOrIvaCleanly(
        double rawCost,
        double taxPct,
        double expected)
    {
        var updated = PurchasePricingCalculator.ApplyTaxPercentage((decimal)rawCost, (decimal)taxPct);
        Assert.Equal((decimal)expected, updated);
    }

    [Fact]
    public void Calculator_WeightedAverageCost_ShouldAveragePositiveStockAndUseDirectCostOnEdgeCases()
    {
        // Normal: 10 units @ $10 + 10 incoming @ $14 -> $240 / 20 = $12.00
        var averaged = PurchasePricingCalculator.CalculateWeightedAverageCost(
            previousStock: 10m,
            previousPurchasePrice: 10m,
            receivedQuantity: 10m,
            effectiveUnitCost: 14m,
            averagePurchasePrice: true);
        Assert.Equal(12.00m, averaged);

        // Zero previous stock -> direct cost
        Assert.Equal(14.00m, PurchasePricingCalculator.CalculateWeightedAverageCost(0m, 10m, 5m, 14m, true));

        // Negative previous stock -> direct cost (cannot distort with negative weight)
        Assert.Equal(14.00m, PurchasePricingCalculator.CalculateWeightedAverageCost(-3m, 10m, 5m, 14m, true));

        // Missing previous purchase price -> direct cost
        Assert.Equal(14.00m, PurchasePricingCalculator.CalculateWeightedAverageCost(10m, null, 5m, 14m, true));

        // Averaging toggle disabled -> direct cost
        Assert.Equal(14.00m, PurchasePricingCalculator.CalculateWeightedAverageCost(10m, 10m, 5m, 14m, false));
    }

    [Fact]
    public void Purchase_DraftUpdateAndComplete_ShouldEnforceLifecycleAndValidation()
    {
        var prodA = Guid.CreateVersion7();
        var prodB = Guid.CreateVersion7();

        var created = Purchase.CreateDraft(
            folio: 1,
            supplierId: Guid.CreateVersion7(),
            supplierNameSnapshot: "Distribuidora Centro",
            notes: "Remisión 99",
            averagePurchasePrice: true,
            itemDrafts: [MakeDraft("Prod A", qty: 2m, unitCost: 10m, productId: prodA)],
            utcNow: Now);

        Assert.True(created.IsSuccess);
        var purchase = created.Value;
        Assert.Equal("#C00001", purchase.FolioDisplay);
        Assert.Equal(PurchaseStatus.Draft, purchase.Status);
        Assert.Equal(20.00m, purchase.Total);

        // Edit draft: add second item including bonus-only promo at $0.00
        var updated = purchase.UpdateDraft(
            supplierId: null,
            supplierNameSnapshot: null,
            notes: null,
            averagePurchasePrice: false,
            itemDrafts:
            [
                MakeDraft("Prod A", qty: 3m, unitCost: 12m, productId: prodA),
                MakeDraft("Promo B", qty: 0m, bonus: 2m, prorate: false, unitCost: 0m, salePrice: 10m, productId: prodB),
            ],
            utcNow: Now.AddMinutes(5));

        Assert.True(updated.IsSuccess);
        Assert.Equal(2, purchase.Items.Count);
        Assert.Equal(36.00m, purchase.Total);
        Assert.False(purchase.AveragePurchasePrice);

        // Complete
        var completed = purchase.Complete(Now.AddMinutes(10));
        Assert.True(completed.IsSuccess);
        Assert.Equal(PurchaseStatus.Completed, purchase.Status);
        Assert.NotNull(purchase.CompletedAtUtc);

        // Completed purchase cannot be edited or re-completed
        Assert.Equal("Purchase.AlreadyCompleted", purchase.UpdateDraft(null, null, null, true, [MakeDraft()], Now.AddMinutes(11)).Error.Code);
        Assert.Equal("Purchase.AlreadyCompleted", purchase.Complete(Now.AddMinutes(11)).Error.Code);
    }

    [Fact]
    public void Purchase_InvalidInputs_ShouldReturnExpectedDomainErrors()
    {
        var dupId = Guid.CreateVersion7();
        Assert.Equal("Purchase.InvalidFolio", Purchase.CreateDraft(0, null, null, null, true, [MakeDraft()], Now).Error.Code);
        Assert.Equal("Purchase.EmptyItems", Purchase.CreateDraft(1, null, null, null, true, [], Now).Error.Code);
        Assert.Equal("Purchase.NotesTooLong", Purchase.CreateDraft(1, null, null, new string('N', 501), true, [MakeDraft()], Now).Error.Code);
        Assert.Equal("Purchase.DuplicateProduct", Purchase.CreateDraft(1, null, null, null, true, [MakeDraft(productId: dupId), MakeDraft(productId: dupId)], Now).Error.Code);
        Assert.Equal("PurchaseItem.InvalidQuantity", Purchase.CreateDraft(1, null, null, null, true, [MakeDraft(qty: 0m, bonus: 0m)], Now).Error.Code);
        Assert.Equal("PurchaseItem.InvalidUnitCost", Purchase.CreateDraft(1, null, null, null, true, [MakeDraft(unitCost: -1m)], Now).Error.Code);
        Assert.Equal("PurchaseItem.InvalidSalePrice", Purchase.CreateDraft(1, null, null, null, true, [MakeDraft(salePrice: -1m)], Now).Error.Code);
    }
}
