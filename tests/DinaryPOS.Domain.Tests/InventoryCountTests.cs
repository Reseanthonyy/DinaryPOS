using DinaryPOS.Domain.InventoryCounts;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class InventoryCountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateDraft_WithExplicitZeroDecimalAndPositiveItems_ShouldComputeDifferencesAndCostTotals()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var result = InventoryCount.CreateDraft(
            folio: 1,
            notes: "  Conteo pasillo bebidas  ",
            itemDrafts:
            [
                new InventoryCountItemDraft(p1, "Coca 600ml", "750101", "FEMSA", "pz", 15m, 13m, 12.50m),   // -2 u = -$25.00
                new InventoryCountItemDraft(p2, "Agua 1L", "750102", null, "pz", 4m, 0m, 8.00m),            // -4 u = -$32.00 (0 explícito)
                new InventoryCountItemDraft(p3, "Azúcar kg", "750103", "Aurrera", "kg", 2m, 3.25m, 24.00m), // +1.25 u = +$30.00
            ],
            utcNow: Now,
            userId: userId,
            userNameSnapshot: "  Rosa María  ");

        Assert.True(result.IsSuccess);
        var count = result.Value;
        Assert.Equal("#I00001", count.FolioDisplay);
        Assert.Equal(InventoryCountStatus.Draft, count.Status);
        Assert.Equal("Conteo pasillo bebidas", count.Notes);
        Assert.Equal("Rosa María", count.UserNameSnapshot);
        Assert.Equal(1.25m, count.TotalOverageUnits);
        Assert.Equal(6m, count.TotalShortageUnits);
        Assert.Equal(-4.75m, count.NetUnitDifference);
        Assert.Equal(-27.00m, count.TotalCostDifference);

        var zeroItem = Assert.Single(count.Items, i => i.ProductId == p2);
        Assert.Equal(0m, zeroItem.CountedQuantity);
        Assert.Equal(-4m, zeroItem.Difference);
    }

    [Fact]
    public void CreateDraft_WithNegativeCountOrDuplicateProduct_ShouldFailValidation()
    {
        var p1 = Guid.NewGuid();

        var negative = InventoryCount.CreateDraft(
            folio: 1,
            notes: null,
            itemDrafts: [new InventoryCountItemDraft(p1, "Prod", null, null, "pz", 5m, -1m, 10m)],
            utcNow: Now);
        Assert.True(negative.IsFailure);
        Assert.Equal("InventoryCountItem.NegativeCount", negative.Error.Code);

        var duplicate = InventoryCount.CreateDraft(
            folio: 1,
            notes: null,
            itemDrafts:
            [
                new InventoryCountItemDraft(p1, "Prod", null, null, "pz", 5m, 4m, 10m),
                new InventoryCountItemDraft(p1, "Prod", null, null, "pz", 5m, 3m, 10m),
            ],
            utcNow: Now);
        Assert.True(duplicate.IsFailure);
        Assert.Equal("InventoryCount.DuplicateProduct", duplicate.Error.Code);
    }

    [Fact]
    public void Complete_ShouldRecomputeAfterCompletionSnapshotAndPreventSubsequentDraftEdits()
    {
        var p1 = Guid.NewGuid();
        var count = InventoryCount.CreateDraft(
            folio: 7,
            notes: null,
            itemDrafts: [new InventoryCountItemDraft(p1, "Refresco", "7501", "Coca-Cola", "pz", 15m, 13m, 10m)],
            utcNow: Now).Value;

        // While draft was open, 1 unit was sold in POS -> real stock at completion is 14
        var item = Assert.Single(count.Items);
        item.ApplyCompletionSnapshot(currentStockAtCompletion: 14m, unitCost: 11m);

        var complete = count.Complete(Now.AddMinutes(5));
        Assert.True(complete.IsSuccess);
        Assert.Equal(InventoryCountStatus.Completed, count.Status);
        Assert.Equal(14m, item.PreviousStockSnapshot);
        Assert.Equal(-1m, item.Difference);
        Assert.Equal(-11.00m, item.CostDifference);
        Assert.Equal(-1m, count.NetUnitDifference);
        Assert.Equal(-11.00m, count.TotalCostDifference);

        var editAfter = count.UpdateDraft(
            notes: "Intento edición",
            itemDrafts: [new InventoryCountItemDraft(p1, "Refresco", "7501", "Coca-Cola", "pz", 14m, 10m, 11m)],
            utcNow: Now.AddMinutes(10));
        Assert.True(editAfter.IsFailure);
        Assert.Equal("InventoryCount.AlreadyCompleted", editAfter.Error.Code);

        var completeAgain = count.Complete(Now.AddMinutes(11));
        Assert.True(completeAgain.IsFailure);
        Assert.Equal("InventoryCount.AlreadyCompleted", completeAgain.Error.Code);
    }
}
