using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Sales;

/// <summary>
/// Immutable historical snapshot of a single product line sold within a <see cref="Sale"/>.
/// </summary>
public sealed class SaleItem : Entity
{
    private SaleItem()
    {
    }

    public Guid SaleId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public string? BarcodeSnapshot { get; private set; }

    public string UnitSymbol { get; private set; } = "pz";

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal? DiscountPercent { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal? PurchasePriceSnapshot { get; private set; }

    public bool AppliedWholesale { get; private set; }

    public decimal? TaxRate { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    /// <summary>
    /// Realized net profit for this line (Subtotal - PurchasePriceSnapshot * Quantity).
    /// Null when the product had no purchase price recorded at the time of sale.
    /// </summary>
    public decimal? Profit { get; private set; }

    public bool IsReturned { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    internal void MarkReturned(DateTimeOffset utcNow)
    {
        IsReturned = true;
        ReturnedAtUtc = utcNow;
    }

    internal static Result<SaleItem> Create(Guid saleId, SaleItemDraft draft)
    {
        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<SaleItem>(
                DomainError.Validation("SaleItem.MissingProduct", "Cada renglón debe pertenecer a un producto válido."));
        }

        var cleanName = draft.ProductName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<SaleItem>(
                DomainError.Validation("SaleItem.EmptyName", "El nombre del producto en la venta es obligatorio."));
        }

        if (draft.Quantity <= 0m)
        {
            return Result.Failure<SaleItem>(
                DomainError.Validation("SaleItem.InvalidQuantity", "La cantidad vendida debe ser mayor a cero."));
        }

        if (draft.UnitPrice < 0m)
        {
            return Result.Failure<SaleItem>(
                DomainError.Validation("SaleItem.InvalidPrice", "El precio unitario no puede ser negativo."));
        }

        if (draft.DiscountPercent is < 0m or > 100m)
        {
            return Result.Failure<SaleItem>(
                DomainError.Validation("SaleItem.InvalidDiscount", "El descuento porcentual debe estar entre 0 y 100."));
        }

        var normalizedQty = Math.Round(draft.Quantity, 4, MidpointRounding.AwayFromZero);
        var normalizedUnitPrice = RoundCurrency(draft.UnitPrice);
        var grossSubtotal = RoundCurrency(normalizedQty * normalizedUnitPrice);

        var discountPercent = draft.DiscountPercent is > 0m
            ? Math.Round(draft.DiscountPercent.Value, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var discountAmount = discountPercent.HasValue
            ? RoundCurrency(grossSubtotal * (discountPercent.Value / 100m))
            : 0m;
        var subtotal = RoundCurrency(Math.Max(0m, grossSubtotal - discountAmount));

        var taxRate = draft.TaxRate is > 0m
            ? Math.Round(draft.TaxRate.Value, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var taxAmount = taxRate.HasValue
            ? RoundCurrency(subtotal * (taxRate.Value / 100m))
            : 0m;
        var lineTotal = RoundCurrency(subtotal + taxAmount);

        decimal? purchaseSnapshot = draft.PurchasePriceSnapshot.HasValue
            ? RoundCurrency(draft.PurchasePriceSnapshot.Value)
            : null;

        decimal? profit = purchaseSnapshot.HasValue
            ? RoundCurrency(subtotal - RoundCurrency(purchaseSnapshot.Value * normalizedQty))
            : null;

        var item = new SaleItem
        {
            SaleId = saleId,
            ProductId = draft.ProductId,
            ProductName = cleanName,
            BarcodeSnapshot = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim(),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            Quantity = normalizedQty,
            UnitPrice = normalizedUnitPrice,
            DiscountPercent = discountPercent,
            DiscountAmount = discountAmount,
            PurchasePriceSnapshot = purchaseSnapshot,
            AppliedWholesale = draft.AppliedWholesale,
            TaxRate = taxRate,
            Subtotal = subtotal,
            TaxAmount = taxAmount,
            LineTotal = lineTotal,
            Profit = profit,
        };

        return Result.Success(item);
    }

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed record SaleItemDraft(
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitPrice,
    decimal? PurchasePriceSnapshot,
    bool AppliedWholesale,
    decimal? TaxRate,
    decimal? DiscountPercent = null);
