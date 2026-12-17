using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Shrinkages;

public sealed class Shrinkage : Entity
{
    private readonly List<ShrinkageItem> _items = [];

    private Shrinkage()
    {
    }

    public long Folio { get; private set; }

    public ShrinkageStatus Status { get; private set; } = ShrinkageStatus.Draft;

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public string? Notes { get; private set; }

    public decimal TotalUnits { get; private set; }

    public decimal TotalCost { get; private set; }

    public int ItemsWithoutCostCount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public IReadOnlyCollection<ShrinkageItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#M{Folio:D5}";

    public static Result<Shrinkage> CreateDraft(
        long folio,
        string? notes,
        IReadOnlyList<ShrinkageItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (folio <= 0)
        {
            return Result.Failure<Shrinkage>(
                DomainError.Validation("Shrinkage.InvalidFolio", "El folio de la merma debe ser mayor a cero."));
        }

        var validation = ValidateMetadataAndDrafts(notes, itemDrafts);
        if (validation.IsFailure)
        {
            return Result.Failure<Shrinkage>(validation.Error);
        }

        var shrinkage = new Shrinkage
        {
            Folio = folio,
            Status = ShrinkageStatus.Draft,
            UserId = userId,
            UserNameSnapshot = NormalizeOptional(userNameSnapshot),
            Notes = NormalizeOptional(notes),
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
        string? notes,
        IReadOnlyList<ShrinkageItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (Status != ShrinkageStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("Shrinkage.AlreadyCompleted", "No se puede editar una merma ya concluida."));
        }

        var validation = ValidateMetadataAndDrafts(notes, itemDrafts);
        if (validation.IsFailure)
        {
            return validation;
        }

        Notes = NormalizeOptional(notes);
        if (userId.HasValue || !string.IsNullOrWhiteSpace(userNameSnapshot))
        {
            UserId = userId;
            UserNameSnapshot = NormalizeOptional(userNameSnapshot);
        }

        var replaceResult = ReplaceItems(itemDrafts);
        if (replaceResult.IsFailure)
        {
            return replaceResult;
        }

        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public Result Complete(DateTimeOffset utcNow, Guid? userId = null, string? userNameSnapshot = null)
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

        if (userId.HasValue || !string.IsNullOrWhiteSpace(userNameSnapshot))
        {
            UserId = userId;
            UserNameSnapshot = NormalizeOptional(userNameSnapshot);
        }

        RecalculateTotals();
        Status = ShrinkageStatus.Completed;
        CompletedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public void RecalculateTotals()
    {
        TotalUnits = ShrinkageItem.RoundQuantity(_items.Sum(i => i.Quantity));
        TotalCost = ShrinkageItem.RoundCurrency(_items.Sum(i => i.LineTotalCost));
        ItemsWithoutCostCount = _items.Count(i => !i.UnitCostSnapshot.HasValue);
    }

    private Result ReplaceItems(IReadOnlyList<ShrinkageItemDraft> itemDrafts)
    {
        var builtItems = new List<ShrinkageItem>(itemDrafts.Count);
        foreach (var draft in itemDrafts)
        {
            var itemResult = ShrinkageItem.Create(Id, draft);
            if (itemResult.IsFailure)
            {
                return Result.Failure(itemResult.Error);
            }

            builtItems.Add(itemResult.Value);
        }

        _items.Clear();
        _items.AddRange(builtItems);
        RecalculateTotals();
        return Result.Success();
    }

    private static Result ValidateMetadataAndDrafts(
        string? notes,
        IReadOnlyList<ShrinkageItemDraft> itemDrafts)
    {
        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura la merma de al menos un producto."));
        }

        var cleanNotes = NormalizeOptional(notes);
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure(
                DomainError.Validation("Shrinkage.NotesTooLong", "La nota o referencia no puede exceder 500 caracteres."));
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

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
