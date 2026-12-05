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

    public decimal ReturnedQuantity { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    public decimal ActiveQuantity => Math.Max(0m, Quantity - ReturnedQuantity);

    internal Result<decimal> ReturnQuantity(decimal quantityToReturn, DateTimeOffset utcNow)
    {
        var available = ActiveQuantity;
        if (available <= 0m || IsReturned)
        {
            return Result.Failure<decimal>(
                DomainError.Conflict("SaleItem.AlreadyReturned", "Este producto ya fue devuelto por completo."));
        }

        var normalized = SalePricingCalculator.RoundQuantity(quantityToReturn);
        if (normalized <= 0m)
        {
            return Result.Failure<decimal>(
                DomainError.Validation("SaleItem.InvalidReturnQuantity", "La cantidad a devolver debe ser mayor a cero."));
        }

        if (normalized > available)
        {
            return Result.Failure<decimal>(
                DomainError.Validation(
                    "SaleItem.ReturnExceedsQuantity",
                    $"Solo quedan {available:0.####} {UnitSymbol} disponibles para devolver."));
        }

        ReturnedQuantity = SalePricingCalculator.RoundQuantity(ReturnedQuantity + normalized);
        ReturnedAtUtc = utcNow;
        if (ActiveQuantity <= 0m)
        {
            ReturnedQuantity = Quantity;
            IsReturned = true;
        }

        return Result.Success(normalized);
    }

    internal SaleLineAmounts GetActiveAmounts()
        => SalePricingCalculator.CalculateLine(ActiveQuantity, UnitPrice, DiscountPercent, TaxRate);

    internal decimal? GetActiveProfit(SaleLineAmounts activeAmounts)
        => PurchasePriceSnapshot.HasValue
            ? SalePricingCalculator.RoundCurrency(
                activeAmounts.Subtotal - SalePricingCalculator.RoundCurrency(PurchasePriceSnapshot.Value * ActiveQuantity))
            : null;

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

        var amounts = SalePricingCalculator.CalculateLine(
            draft.Quantity,
            draft.UnitPrice,
            draft.DiscountPercent,
            draft.TaxRate);

        decimal? purchaseSnapshot = draft.PurchasePriceSnapshot.HasValue
            ? SalePricingCalculator.RoundCurrency(draft.PurchasePriceSnapshot.Value)
            : null;

        decimal? profit = purchaseSnapshot.HasValue
            ? SalePricingCalculator.RoundCurrency(
                amounts.Subtotal - SalePricingCalculator.RoundCurrency(purchaseSnapshot.Value * amounts.NormalizedQuantity))
            : null;

        var item = new SaleItem
        {
            SaleId = saleId,
            ProductId = draft.ProductId,
            ProductName = cleanName,
            BarcodeSnapshot = string.IsNullOrWhiteSpace(draft.BarcodeSnapshot) ? null : draft.BarcodeSnapshot.Trim(),
            UnitSymbol = string.IsNullOrWhiteSpace(draft.UnitSymbol) ? "pz" : draft.UnitSymbol.Trim(),
            Quantity = amounts.NormalizedQuantity,
            UnitPrice = amounts.NormalizedUnitPrice,
            DiscountPercent = amounts.DiscountPercent,
            DiscountAmount = amounts.DiscountAmount,
            PurchasePriceSnapshot = purchaseSnapshot,
            AppliedWholesale = draft.AppliedWholesale,
            TaxRate = amounts.TaxRate,
            Subtotal = amounts.Subtotal,
            TaxAmount = amounts.TaxAmount,
            LineTotal = amounts.LineTotal,
            Profit = profit,
        };

        return Result.Success(item);
    }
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
