using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Shrinkage;

public sealed class Shrinkage : Entity
{
    private readonly List<ShrinkageItem> _items = [];

    private Shrinkage()
    {
    }

    public long Folio { get; private set; }

    public ShrinkageStatus Status { get; private set; } = ShrinkageStatus.Draft;

    public decimal TotalUnits { get; private set; }

    public decimal TotalCostLoss { get; private set; }

    public decimal TotalSaleValueLoss { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public IReadOnlyCollection<ShrinkageItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#M{Folio:D5}";

    public static Result<Shrinkage> CreateDraft(
        long folio,
        IReadOnlyList<ShrinkageItemDraft> itemDrafts,
        DateTimeOffset utcNow)
    {
        if (folio <= 0)
        {
            return Result.Failure<Shrinkage>(
                DomainError.Validation("Shrinkage.InvalidFolio", "El folio de merma debe ser mayor a cero."));
        }

        var check = ValidateDraftItems(itemDrafts);
        if (check.IsFailure)
        {
            return Result.Failure<Shrinkage>(check.Error);
        }

        var shrinkage = new Shrinkage
        {
            Folio = folio,
            Status = ShrinkageStatus.Draft,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        var buildResult = shrinkage.ReplaceItems(itemDrafts);
        if (buildResult.IsFailure)
        {
            return Result.Failure<Shrinkage>(buildResult.Error);
        }

        return Result.Success(shrinkage);
    }

    public Result UpdateDraft(
        IReadOnlyList<ShrinkageItemDraft> itemDrafts,
        DateTimeOffset utcNow)
    {
        if (Status != ShrinkageStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("Shrinkage.AlreadyCompleted", "No se puede editar una merma ya concluida."));
        }

        var check = ValidateDraftItems(itemDrafts);
        if (check.IsFailure)
        {
            return check;
        }

        var replaceResult = ReplaceItems(itemDrafts);
        if (replaceResult.IsFailure)
        {
            return replaceResult;
        }

        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public Result Complete(DateTimeOffset utcNow)
    {
        if (Status == ShrinkageStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict("Shrinkage.AlreadyCompleted", "Esta merma ya fue concluida."));
        }

        if (_items.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura al menos un producto antes de concluir la merma."));
        }

        RecalculateTotals();
        Status = ShrinkageStatus.Completed;
        CompletedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public void RecalculateTotals()
    {
        TotalUnits = ShrinkageStockCalculator.RoundQuantity(_items.Sum(i => i.Quantity));
        TotalCostLoss = ShrinkageStockCalculator.RoundCurrency(_items.Sum(i => i.TotalCostLoss));
        TotalSaleValueLoss = ShrinkageStockCalculator.RoundCurrency(_items.Sum(i => i.TotalSaleValueLoss));
    }

    private Result ReplaceItems(IReadOnlyList<ShrinkageItemDraft> itemDrafts)
    {
        var built = new List<ShrinkageItem>(itemDrafts.Count);
        foreach (var draft in itemDrafts)
        {
            var itemResult = ShrinkageItem.Create(Id, draft);
            if (itemResult.IsFailure)
            {
                return Result.Failure(itemResult.Error);
            }

            built.Add(itemResult.Value);
        }

        _items.Clear();
        _items.AddRange(built);
        RecalculateTotals();
        return Result.Success();
    }

    private static Result ValidateDraftItems(IReadOnlyList<ShrinkageItemDraft> itemDrafts)
    {
        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura al menos un producto con cantidad de merma mayor a cero."));
        }

        var seenProducts = new HashSet<Guid>();
        foreach (var draft in itemDrafts)
        {
            if (!seenProducts.Add(draft.ProductId))
            {
                return Result.Failure(
                    DomainError.Validation("Shrinkage.DuplicateProduct", "No puedes repetir el mismo producto en la misma merma."));
            }
        }

        return Result.Success();
    }
}
