using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Domain.Quotations;

public sealed record QuotationItemDraft(
    Guid ProductId,
    string ProductNameSnapshot,
    string? BarcodeSnapshot,
    string UnitSymbolSnapshot,
    decimal Quantity,
    decimal UnitPriceSnapshot,
    decimal? CustomUnitPrice,
    bool AppliedWholesale,
    decimal? TaxRate,
    decimal? DiscountPercent);

public sealed class QuotationItem : Entity
{
    private QuotationItem()
    {
    }

    public Guid QuotationId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductNameSnapshot { get; private set; } = string.Empty;

    public string? BarcodeSnapshot { get; private set; }

    public string UnitSymbolSnapshot { get; private set; } = "pz";

    public decimal Quantity { get; private set; }

    public decimal UnitPriceSnapshot { get; private set; }

    public decimal? CustomUnitPrice { get; private set; }

    public bool AppliedWholesale { get; private set; }

    public decimal? DiscountPercent { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal? TaxRate { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    public static Result<QuotationItem> Create(Guid quotationId, QuotationItemDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.ProductId == Guid.Empty)
        {
            return Result.Failure<QuotationItem>(
                DomainError.Validation("QuotationItem.InvalidProduct", "Producto inválido en la cotización."));
        }

        if (draft.Quantity <= 0m)
        {
            return Result.Failure<QuotationItem>(
                DomainError.Validation("QuotationItem.InvalidQuantity", "La cantidad debe ser mayor a cero."));
        }

        var normalizedUnitPrice = SalePricingCalculator.RoundCurrency(draft.UnitPriceSnapshot);
        if (normalizedUnitPrice < 0m)
        {
            return Result.Failure<QuotationItem>(
                DomainError.Validation("QuotationItem.InvalidUnitPrice", "El precio unitario no puede ser negativo."));
        }

        decimal? normalizedCustomPrice = draft.CustomUnitPrice.HasValue
            ? SalePricingCalculator.RoundCurrency(draft.CustomUnitPrice.Value)
            : null;
        if (normalizedCustomPrice is < 0m)
        {
            return Result.Failure<QuotationItem>(
                DomainError.Validation("QuotationItem.InvalidCustomPrice", "El precio manual no puede ser negativo."));
        }

        decimal? normalizedDiscount = draft.DiscountPercent is > 0m
            ? Math.Round(draft.DiscountPercent.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        if (normalizedDiscount is > 100m)
        {
            return Result.Failure<QuotationItem>(
                DomainError.Validation("QuotationItem.InvalidDiscount", "El descuento no puede ser mayor al 100%."));
        }

        var normalizedQuantity = Math.Round(draft.Quantity, 4, MidpointRounding.AwayFromZero);
        var effectiveUnitPrice = normalizedCustomPrice ?? normalizedUnitPrice;
        var amounts = SalePricingCalculator.CalculateLine(
            normalizedQuantity,
            effectiveUnitPrice,
            normalizedDiscount,
            draft.TaxRate);

        var name = (draft.ProductNameSnapshot ?? string.Empty).Trim();
        var unit = string.IsNullOrWhiteSpace(draft.UnitSymbolSnapshot) ? "pz" : draft.UnitSymbolSnapshot.Trim();
        var barcode = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim();

        return Result.Success(new QuotationItem
        {
            QuotationId = quotationId,
            ProductId = draft.ProductId,
            ProductNameSnapshot = name,
            BarcodeSnapshot = barcode,
            UnitSymbolSnapshot = unit,
            Quantity = normalizedQuantity,
            UnitPriceSnapshot = effectiveUnitPrice,
            CustomUnitPrice = normalizedCustomPrice,
            AppliedWholesale = !normalizedCustomPrice.HasValue && draft.AppliedWholesale,
            DiscountPercent = normalizedDiscount,
            DiscountAmount = amounts.DiscountAmount,
            TaxRate = draft.TaxRate,
            Subtotal = amounts.Subtotal,
            TaxAmount = amounts.TaxAmount,
            LineTotal = amounts.LineTotal,
        });
    }
}
