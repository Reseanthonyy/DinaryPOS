using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Purchases;

public sealed class Purchase : Entity
{
    private readonly List<PurchaseItem> _items = [];

    private Purchase()
    {
    }

    public long Folio { get; private set; }

    public PurchaseStatus Status { get; private set; } = PurchaseStatus.Draft;

    public Guid? SupplierId { get; private set; }

    public string? SupplierNameSnapshot { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public string? Notes { get; private set; }

    public bool AveragePurchasePrice { get; private set; } = true;

    public decimal Total { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public IReadOnlyCollection<PurchaseItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#C{Folio:D5}";

    public static Result<Purchase> CreateDraft(
        long folio,
        Guid? supplierId,
        string? supplierNameSnapshot,
        string? notes,
        bool averagePurchasePrice,
        IReadOnlyList<PurchaseItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (folio <= 0)
        {
            return Result.Failure<Purchase>(
                DomainError.Validation("Purchase.InvalidFolio", "El folio de compra debe ser mayor a cero."));
        }

        var metadataCheck = ValidateMetadataAndDrafts(notes, itemDrafts);
        if (metadataCheck.IsFailure)
        {
            return Result.Failure<Purchase>(metadataCheck.Error);
        }

        var purchase = new Purchase
        {
            Folio = folio,
            Status = PurchaseStatus.Draft,
            SupplierId = supplierId,
            SupplierNameSnapshot = NormalizeOptional(supplierNameSnapshot),
            UserId = userId,
            UserNameSnapshot = NormalizeOptional(userNameSnapshot),
            Notes = NormalizeOptional(notes),
            AveragePurchasePrice = averagePurchasePrice,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        var buildResult = purchase.ReplaceItems(itemDrafts);
        if (buildResult.IsFailure)
        {
            return Result.Failure<Purchase>(buildResult.Error);
        }

        return Result.Success(purchase);
    }

    public Result UpdateDraft(
        Guid? supplierId,
        string? supplierNameSnapshot,
        string? notes,
        bool averagePurchasePrice,
        IReadOnlyList<PurchaseItemDraft> itemDrafts,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (Status != PurchaseStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("Purchase.AlreadyCompleted", "No se puede editar una compra ya concluida."));
        }

        var metadataCheck = ValidateMetadataAndDrafts(notes, itemDrafts);
        if (metadataCheck.IsFailure)
        {
            return metadataCheck;
        }

        SupplierId = supplierId;
        SupplierNameSnapshot = NormalizeOptional(supplierNameSnapshot);
        Notes = NormalizeOptional(notes);
        AveragePurchasePrice = averagePurchasePrice;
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
        if (Status == PurchaseStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict("Purchase.AlreadyCompleted", "Esta compra ya fue concluida."));
        }

        if (_items.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Purchase.EmptyItems", "Agrega al menos un producto antes de concluir la compra."));
        }

        if (userId.HasValue || !string.IsNullOrWhiteSpace(userNameSnapshot))
        {
            UserId = userId;
            UserNameSnapshot = NormalizeOptional(userNameSnapshot);
        }

        Status = PurchaseStatus.Completed;
        CompletedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    private Result ReplaceItems(IReadOnlyList<PurchaseItemDraft> itemDrafts)
    {
        var builtItems = new List<PurchaseItem>(itemDrafts.Count);
        foreach (var draft in itemDrafts)
        {
            var itemResult = PurchaseItem.Create(Id, draft);
            if (itemResult.IsFailure)
            {
                return Result.Failure(itemResult.Error);
            }

            builtItems.Add(itemResult.Value);
        }

        _items.Clear();
        _items.AddRange(builtItems);
        Total = PurchasePricingCalculator.RoundCurrency(_items.Sum(i => i.Subtotal));
        return Result.Success();
    }

    private static Result ValidateMetadataAndDrafts(
        string? notes,
        IReadOnlyList<PurchaseItemDraft> itemDrafts)
    {
        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Purchase.EmptyItems", "Captura al menos un producto con cantidad o regalo mayor a cero."));
        }

        var cleanNotes = NormalizeOptional(notes);
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure(
                DomainError.Validation("Purchase.NotesTooLong", "La nota o referencia no puede exceder 500 caracteres."));
        }

        var seenProducts = new HashSet<Guid>();
        foreach (var draft in itemDrafts)
        {
            if (!seenProducts.Add(draft.ProductId))
            {
                return Result.Failure(
                    DomainError.Validation("Purchase.DuplicateProduct", "No puedes repetir el mismo producto en la misma compra."));
            }
        }

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
