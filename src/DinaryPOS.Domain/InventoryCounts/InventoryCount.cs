using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.InventoryCounts;

public sealed class InventoryCount : Entity
{
    private readonly List<InventoryCountItem> _items = [];

    private InventoryCount()
    {
    }

    public long Folio { get; private set; }

    public InventoryCountStatus Status { get; private set; } = InventoryCountStatus.Draft;

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public string? Notes { get; private set; }

    public decimal TotalOverageUnits { get; private set; }

    public decimal TotalShortageUnits { get; private set; }

    public decimal NetUnitDifference { get; private set; }

    public decimal TotalCostDifference { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public IReadOnlyCollection<InventoryCountItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#I{Folio:D5}";

    public static Result<InventoryCount> CreateDraft(
        long folio,
        string? notes,
        IReadOnlyList<InventoryCountItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (folio <= 0)
        {
            return Result.Failure<InventoryCount>(
                DomainError.Validation("InventoryCount.InvalidFolio", "El folio del inventario debe ser mayor a cero."));
        }

        var validation = ValidateMetadataAndDrafts(notes, itemDrafts);
        if (validation.IsFailure)
        {
            return Result.Failure<InventoryCount>(validation.Error);
        }

        var count = new InventoryCount
        {
            Folio = folio,
            Status = InventoryCountStatus.Draft,
            UserId = userId,
            UserNameSnapshot = NormalizeOptional(userNameSnapshot),
            Notes = NormalizeOptional(notes),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        var buildResult = count.ReplaceItems(itemDrafts);
        if (buildResult.IsFailure)
        {
            return Result.Failure<InventoryCount>(buildResult.Error);
        }

        return Result.Success(count);
    }

    public Result UpdateDraft(
        string? notes,
        IReadOnlyList<InventoryCountItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (Status != InventoryCountStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("InventoryCount.AlreadyCompleted", "No se puede editar un inventario ya concluido."));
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
        if (Status == InventoryCountStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict("InventoryCount.AlreadyCompleted", "Este inventario ya fue concluido."));
        }

        if (_items.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("InventoryCount.EmptyItems", "Captura al menos un producto antes de concluir el inventario."));
        }

        if (userId.HasValue || !string.IsNullOrWhiteSpace(userNameSnapshot))
        {
            UserId = userId;
            UserNameSnapshot = NormalizeOptional(userNameSnapshot);
        }

        RecalculateTotals();
        Status = InventoryCountStatus.Completed;
        CompletedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public void RecalculateTotals()
    {
        TotalOverageUnits = InventoryCountItem.RoundQuantity(_items.Where(i => i.Difference > 0m).Sum(i => i.Difference));
        TotalShortageUnits = InventoryCountItem.RoundQuantity(_items.Where(i => i.Difference < 0m).Sum(i => Math.Abs(i.Difference)));
        NetUnitDifference = InventoryCountItem.RoundQuantity(TotalOverageUnits - TotalShortageUnits);
        TotalCostDifference = InventoryCountItem.RoundCurrency(_items.Sum(i => i.CostDifference));
    }

    private Result ReplaceItems(IReadOnlyList<InventoryCountItemDraft> itemDrafts)
    {
        var builtItems = new List<InventoryCountItem>(itemDrafts.Count);
        foreach (var draft in itemDrafts)
        {
            var itemResult = InventoryCountItem.Create(Id, draft);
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
        IReadOnlyList<InventoryCountItemDraft> itemDrafts)
    {
        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("InventoryCount.EmptyItems", "Captura el conteo de al menos un producto."));
        }

        var cleanNotes = NormalizeOptional(notes);
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure(
                DomainError.Validation("InventoryCount.NotesTooLong", "La nota o referencia no puede exceder 500 caracteres."));
        }

        var seenProducts = new HashSet<Guid>();
        foreach (var draft in itemDrafts)
        {
            if (!seenProducts.Add(draft.ProductId))
            {
                return Result.Failure(
                    DomainError.Validation("InventoryCount.DuplicateProduct", "No puedes repetir el mismo producto en el mismo inventario."));
            }
        }

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
