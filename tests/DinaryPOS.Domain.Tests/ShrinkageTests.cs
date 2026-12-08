using DinaryPOS.Domain.Shrinkage;
using Xunit;
using ShrinkageEntity = DinaryPOS.Domain.Shrinkage.Shrinkage;

namespace DinaryPOS.Domain.Tests;

public sealed class ShrinkageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(10, 3, 3)]
    [InlineData(2, 3, 2)]       // Floors at 0 when shrinkage > current stock
    [InlineData(0, 5, 0)]       // Zero stock deducts 0
    [InlineData(-2, 4, 0)]      // Negative stock does not add phantom stock
    [InlineData(1.255, 2.5, 1.255)]
    public void ComputeStockDeduction_ShouldFloorStockAtZeroWithoutAddingPhantomStock(
        decimal currentStock,
        decimal shrinkageQty,
        decimal expectedDeduction)
    {
        var deduction = ShrinkageStockCalculator.ComputeStockDeduction(currentStock, shrinkageQty);
        Assert.Equal(expectedDeduction, deduction);
    }

    [Fact]
    public void Shrinkage_DraftUpdateAndComplete_ShouldCalculateTotalsAndPreventReEdit()
    {
        var product1 = Guid.NewGuid();
        var product2 = Guid.NewGuid();

        var draft = ShrinkageEntity.CreateDraft(
            1,
            [
                new ShrinkageItemDraft(product1, "Yogurt fresa", "7501", "Lala", "pz", 3m, 12.50m, 18.00m),
            ],
            Now);

        Assert.True(draft.IsSuccess);
        Assert.Equal("#M00001", draft.Value.FolioDisplay);
        Assert.Equal(3m, draft.Value.TotalUnits);
        Assert.Equal(37.50m, draft.Value.TotalCostLoss);

        var update = draft.Value.UpdateDraft(
            [
                new ShrinkageItemDraft(product1, "Yogurt fresa", "7501", "Lala", "pz", 2m, 12.50m, 18.00m),
                new ShrinkageItemDraft(product2, "Queso panela", null, null, "kg", 0.5m, 120.00m, 160.00m),
            ],
            Now.AddMinutes(5));

        Assert.True(update.IsSuccess);
        Assert.Equal(2.5m, draft.Value.TotalUnits);
        Assert.Equal(85.00m, draft.Value.TotalCostLoss);

        var complete = draft.Value.Complete(Now.AddMinutes(10));
        Assert.True(complete.IsSuccess);
        Assert.Equal(ShrinkageStatus.Completed, draft.Value.Status);

        var secondComplete = draft.Value.Complete(Now.AddMinutes(11));
        Assert.True(secondComplete.IsFailure);

        var editAfterComplete = draft.Value.UpdateDraft(
            [new ShrinkageItemDraft(product1, "Yogurt fresa", "7501", "Lala", "pz", 1m, 12.50m, 18.00m)],
            Now.AddMinutes(12));
        Assert.True(editAfterComplete.IsFailure);
    }

    [Fact]
    public void Shrinkage_CreateDraft_ShouldRejectDuplicateProductsOrZeroQuantity()
    {
        var pid = Guid.NewGuid();
        var dup = ShrinkageEntity.CreateDraft(
            1,
            [
                new ShrinkageItemDraft(pid, "A", null, null, "pz", 1m, 10m, 15m),
                new ShrinkageItemDraft(pid, "A", null, null, "pz", 2m, 10m, 15m),
            ],
            Now);
        Assert.True(dup.IsFailure);

        var zero = ShrinkageEntity.CreateDraft(
            1,
            [new ShrinkageItemDraft(pid, "A", null, null, "pz", 0m, 10m, 15m)],
            Now);
        Assert.True(zero.IsFailure);

        var negativeQty = ShrinkageEntity.CreateDraft(
            1,
            [new ShrinkageItemDraft(pid, "A", null, null, "pz", -1m, 10m, 15m)],
            Now);
        Assert.True(negativeQty.IsFailure);

        var badFolio = ShrinkageEntity.CreateDraft(
            0,
            [new ShrinkageItemDraft(pid, "A", null, null, "pz", 1m, 10m, 15m)],
            Now);
        Assert.True(badFolio.IsFailure);
    }

    [Fact]
    public void Shrinkage_BulkDecimalsAndZeroCost_ShouldComputeExactTotals()
    {
        var bulk = ShrinkageEntity.CreateDraft(
            2,
            [
                new ShrinkageItemDraft(Guid.NewGuid(), "Queso oaxaca", null, null, "kg", 0.333m, 99.99m, 150.00m),
                new ShrinkageItemDraft(Guid.NewGuid(), "Muestra gratis", null, null, "pz", 2m, 0m, 20.00m),
            ],
            Now);

        Assert.True(bulk.IsSuccess);
        // 0.333 * 99.99 = 33.29667 -> 33.30; + 0 = 33.30
        Assert.Equal(33.30m, bulk.Value.TotalCostLoss);
        // Sale ref: (0.333 * 150 = 49.95) + (2 * 20 = 40.00) = 89.95
        Assert.Equal(89.95m, bulk.Value.TotalSaleValueLoss);
    }
}
