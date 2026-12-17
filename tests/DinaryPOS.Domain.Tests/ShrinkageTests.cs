using DinaryPOS.Domain.Shrinkages;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class ShrinkageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateDraft_WithValidItemsAndZeroOrNullCost_ShouldComputeTotalsAndNormalizeMissingCost()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var result = Shrinkage.CreateDraft(
            folio: 1,
            notes: "  Lácteos caducados  ",
            itemDrafts:
            [
                new ShrinkageItemDraft(p1, "Yogurt 1L", "750101", "Lala", "pz", 2m, 28.00m, 19.50m),
                new ShrinkageItemDraft(p2, "Queso fresco", "750102", null, "kg", 1.25m, 120.00m, 0m),
                new ShrinkageItemDraft(p3, "Pan dulce", "750103", "Bimbo", "pz", 3m, 15.00m, null),
            ],
            utcNow: Now,
            userId: userId,
            userNameSnapshot: "  Sofía Cajera  ");

        Assert.True(result.IsSuccess);
        var shrinkage = result.Value;
        Assert.Equal("#M00001", shrinkage.FolioDisplay);
        Assert.Equal(ShrinkageStatus.Draft, shrinkage.Status);
        Assert.Equal("Lácteos caducados", shrinkage.Notes);
        Assert.Equal("Sofía Cajera", shrinkage.UserNameSnapshot);
        Assert.Equal(6.25m, shrinkage.TotalUnits);
        Assert.Equal(39.00m, shrinkage.TotalCost);
        Assert.Equal(2, shrinkage.ItemsWithoutCostCount);

        var zeroCostItem = Assert.Single(shrinkage.Items, i => i.ProductId == p2);
        Assert.Null(zeroCostItem.UnitCostSnapshot);
        Assert.Equal(0m, zeroCostItem.LineTotalCost);
        Assert.Equal(120.00m, zeroCostItem.UnitSalePriceSnapshot);
    }

    [Fact]
    public void CreateDraft_WithNonPositiveQuantityDuplicateProductOrTooLongNotes_ShouldFailValidation()
    {
        var p1 = Guid.NewGuid();

        var zeroQty = Shrinkage.CreateDraft(
            folio: 1,
            notes: null,
            itemDrafts: [new ShrinkageItemDraft(p1, "Prod", null, null, "pz", 0m, 20m, 10m)],
            utcNow: Now);
        Assert.True(zeroQty.IsFailure);
        Assert.Equal("ShrinkageItem.InvalidQuantity", zeroQty.Error.Code);

        var negativeQty = Shrinkage.CreateDraft(
            folio: 1,
            notes: null,
            itemDrafts: [new ShrinkageItemDraft(p1, "Prod", null, null, "pz", -2m, 20m, 10m)],
            utcNow: Now);
        Assert.True(negativeQty.IsFailure);
        Assert.Equal("ShrinkageItem.InvalidQuantity", negativeQty.Error.Code);

        var duplicate = Shrinkage.CreateDraft(
            folio: 1,
            notes: null,
            itemDrafts:
            [
                new ShrinkageItemDraft(p1, "Prod", null, null, "pz", 1m, 20m, 10m),
                new ShrinkageItemDraft(p1, "Prod", null, null, "pz", 2m, 20m, 10m),
            ],
            utcNow: Now);
        Assert.True(duplicate.IsFailure);
        Assert.Equal("Shrinkage.DuplicateProduct", duplicate.Error.Code);

        var tooLongNotes = Shrinkage.CreateDraft(
            folio: 1,
            notes: new string('a', 501),
            itemDrafts: [new ShrinkageItemDraft(p1, "Prod", null, null, "pz", 1m, 20m, 10m)],
            utcNow: Now);
        Assert.True(tooLongNotes.IsFailure);
        Assert.Equal("Shrinkage.NotesTooLong", tooLongNotes.Error.Code);
    }

    [Fact]
    public void Complete_ShouldFreezeSnapshotsAndBlockSubsequentEditsOrReCompletion()
    {
        var p1 = Guid.NewGuid();
        var shrinkage = Shrinkage.CreateDraft(
            folio: 4,
            notes: "Botella rota",
            itemDrafts: [new ShrinkageItemDraft(p1, "Refresco", "7501", "FEMSA", "pz", 3m, 20m, 10m)],
            utcNow: Now).Value;

        var item = Assert.Single(shrinkage.Items);
        item.ApplyCompletionSnapshot(unitSalePrice: 22m, unitCost: 12.50m);

        var completedAt = Now.AddMinutes(5);
        var complete = shrinkage.Complete(completedAt, Guid.NewGuid(), "Rosa Admin");
        Assert.True(complete.IsSuccess);
        Assert.Equal(ShrinkageStatus.Completed, shrinkage.Status);
        Assert.Equal(completedAt, shrinkage.CompletedAtUtc);
        Assert.Equal(22.00m, item.UnitSalePriceSnapshot);
        Assert.Equal(12.50m, item.UnitCostSnapshot);
        Assert.Equal(37.50m, item.LineTotalCost);
        Assert.Equal(3m, shrinkage.TotalUnits);
        Assert.Equal(37.50m, shrinkage.TotalCost);
        Assert.Equal(0, shrinkage.ItemsWithoutCostCount);

        var editAfter = shrinkage.UpdateDraft(
            notes: "Intento cambio",
            itemDrafts: [new ShrinkageItemDraft(p1, "Refresco", "7501", "FEMSA", "pz", 1m, 22m, 12.50m)],
            utcNow: Now.AddMinutes(10));
        Assert.True(editAfter.IsFailure);
        Assert.Equal("Shrinkage.AlreadyCompleted", editAfter.Error.Code);

        var completeAgain = shrinkage.Complete(Now.AddMinutes(12));
        Assert.True(completeAgain.IsFailure);
        Assert.Equal("Shrinkage.AlreadyCompleted", completeAgain.Error.Code);
    }
}
