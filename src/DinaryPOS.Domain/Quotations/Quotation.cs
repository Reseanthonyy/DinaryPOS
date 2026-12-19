using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Domain.Quotations;

/// <summary>
/// Saved price quotation that does not affect inventory, cash register shifts, or revenue reports
/// until converted into a completed <see cref="Sale"/>.
/// </summary>
public sealed class Quotation : AuditableEntity
{
    public const int MaxNotesLength = 500;
    public const int MaxSnapshotNameLength = 150;
    public const int MaxSaleFolioSnapshotLength = 40;

    private readonly List<QuotationItem> _items = [];

    private Quotation()
    {
    }

    public long Folio { get; private set; }

    public QuotationStatus Status { get; private set; } = QuotationStatus.Pending;

    public Guid? CustomerId { get; private set; }

    public string? CustomerNameSnapshot { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public string? Notes { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal DiscountTotal { get; private set; }

    public decimal Total { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public Guid? ConvertedSaleId { get; private set; }

    public string? ConvertedSaleFolioSnapshot { get; private set; }

    public IReadOnlyCollection<QuotationItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#COT{Folio:D4}";

    public static Result<Quotation> Create(
        long folio,
        DateTimeOffset utcNow,
        IReadOnlyList<QuotationItemDraft> itemDrafts,
        Guid? customerId = null,
        string? customerNameSnapshot = null,
        string? notes = null,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (folio <= 0)
        {
            return Result.Failure<Quotation>(
                DomainError.Validation("Quotation.InvalidFolio", "El folio de cotización debe ser mayor a cero."));
        }

        var quotation = new Quotation
        {
            Folio = folio,
            Status = QuotationStatus.Pending,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
            IsActive = true,
        };

        var applyResult = quotation.ApplyState(
            utcNow,
            itemDrafts,
            customerId,
            customerNameSnapshot,
            notes,
            userId,
            userNameSnapshot);

        return applyResult.IsFailure
            ? Result.Failure<Quotation>(applyResult.Error)
            : Result.Success(quotation);
    }

    public Result Update(
        DateTimeOffset utcNow,
        IReadOnlyList<QuotationItemDraft> itemDrafts,
        Guid? customerId = null,
        string? customerNameSnapshot = null,
        string? notes = null,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (Status == QuotationStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Quotation.AlreadyCompleted",
                    "Esta cotización ya fue cobrada y no puede modificarse."));
        }

        return ApplyState(
            utcNow,
            itemDrafts,
            customerId,
            customerNameSnapshot,
            notes,
            userId,
            userNameSnapshot);
    }

    public Result MarkCompleted(
        Guid saleId,
        string saleFolioDisplay,
        DateTimeOffset utcNow)
    {
        if (Status == QuotationStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Quotation.AlreadyCompleted",
                    $"La cotización {FolioDisplay} ya fue cobrada anteriormente."));
        }

        if (saleId == Guid.Empty)
        {
            return Result.Failure(
                DomainError.Validation("Quotation.InvalidSaleId", "La venta generada es inválida."));
        }

        Status = QuotationStatus.Completed;
        ConvertedSaleId = saleId;
        ConvertedSaleFolioSnapshot = string.IsNullOrWhiteSpace(saleFolioDisplay) ? null : saleFolioDisplay.Trim();
        CompletedAtUtc = utcNow;
        MarkUpdated(utcNow);

        return Result.Success();
    }

    private Result ApplyState(
        DateTimeOffset utcNow,
        IReadOnlyList<QuotationItemDraft> itemDrafts,
        Guid? customerId,
        string? customerNameSnapshot,
        string? notes,
        Guid? userId,
        string? userNameSnapshot)
    {
        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("Quotation.EmptyItems", "Agrega al menos un producto para guardar la cotización."));
        }

        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (cleanNotes is not null && cleanNotes.Length > MaxNotesLength)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Quotation.NotesTooLong",
                    $"Las notas de la cotización no pueden exceder {MaxNotesLength} caracteres."));
        }

        var builtItems = new List<QuotationItem>(itemDrafts.Count);
        foreach (var draft in itemDrafts)
        {
            var itemResult = QuotationItem.Create(Id, draft);
            if (itemResult.IsFailure)
            {
                return Result.Failure(itemResult.Error);
            }

            builtItems.Add(itemResult.Value);
        }

        _items.Clear();
        _items.AddRange(builtItems);

        CustomerId = customerId;
        CustomerNameSnapshot = NormalizeOptional(customerNameSnapshot);
        UserId = userId;
        UserNameSnapshot = NormalizeOptional(userNameSnapshot);
        Notes = cleanNotes;

        Subtotal = SalePricingCalculator.RoundCurrency(_items.Sum(i => i.Subtotal));
        TaxTotal = SalePricingCalculator.RoundCurrency(_items.Sum(i => i.TaxAmount));
        DiscountTotal = SalePricingCalculator.RoundCurrency(_items.Sum(i => i.DiscountAmount));
        Total = SalePricingCalculator.RoundCurrency(Subtotal + TaxTotal);
        MarkUpdated(utcNow);

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
