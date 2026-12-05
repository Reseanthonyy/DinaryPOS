using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Sales;

/// <summary>
/// Immutable historical record of a completed point-of-sale transaction.
/// </summary>
public sealed class Sale : Entity
{
    private readonly List<SaleItem> _items = [];

    private Sale()
    {
    }

    public long Folio { get; private set; }

    public DateTimeOffset SoldAtUtc { get; private set; }

    public SaleStatus Status { get; private set; } = SaleStatus.Completed;

    public PaymentMethod PaymentMethod { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal Total { get; private set; }

    public decimal CashAmount { get; private set; }

    public decimal CardAmount { get; private set; }

    public decimal TransferAmount { get; private set; }

    public decimal ChangeAmount { get; private set; }

    public decimal? TotalProfit { get; private set; }

    public IReadOnlyCollection<SaleItem> Items => _items.AsReadOnly();

    public string FolioDisplay => $"#{Folio:D6}";

    public static Result<Sale> Create(
        long folio,
        DateTimeOffset soldAtUtc,
        IReadOnlyList<SaleItemDraft> itemDrafts,
        decimal cashAmount,
        decimal cardAmount,
        decimal transferAmount)
    {
        if (folio <= 0)
        {
            return Result.Failure<Sale>(
                DomainError.Validation("Sale.InvalidFolio", "El folio de venta debe ser mayor a cero."));
        }

        if (itemDrafts is null || itemDrafts.Count == 0)
        {
            return Result.Failure<Sale>(
                DomainError.Validation("Sale.EmptyItems", "Agrega al menos un producto antes de cobrar."));
        }

        if (cashAmount < 0m || cardAmount < 0m || transferAmount < 0m)
        {
            return Result.Failure<Sale>(
                DomainError.Validation("Sale.NegativePayment", "Los importes de pago no pueden ser negativos."));
        }

        var sale = new Sale
        {
            Folio = folio,
            SoldAtUtc = soldAtUtc,
            Status = SaleStatus.Completed,
        };

        foreach (var draft in itemDrafts)
        {
            var itemResult = SaleItem.Create(sale.Id, draft);
            if (itemResult.IsFailure)
            {
                return Result.Failure<Sale>(itemResult.Error);
            }

            sale._items.Add(itemResult.Value);
        }

        sale.Subtotal = RoundCurrency(sale._items.Sum(i => i.Subtotal));
        sale.TaxTotal = RoundCurrency(sale._items.Sum(i => i.TaxAmount));
        sale.Total = RoundCurrency(sale._items.Sum(i => i.LineTotal));

        var roundedCash = RoundCurrency(cashAmount);
        var roundedCard = RoundCurrency(cardAmount);
        var roundedTransfer = RoundCurrency(transferAmount);
        var nonCash = RoundCurrency(roundedCard + roundedTransfer);

        if (nonCash > sale.Total)
        {
            return Result.Failure<Sale>(
                DomainError.Validation(
                    "Sale.ExcessNonCashPayment",
                    "El pago con tarjeta o transferencia no puede exceder el total de la venta."));
        }

        var totalTendered = RoundCurrency(roundedCash + nonCash);
        if (totalTendered < sale.Total)
        {
            return Result.Failure<Sale>(
                DomainError.Validation(
                    "Sale.InsufficientPayment",
                    $"El importe recibido (${totalTendered:N2}) es menor al total (${sale.Total:N2})."));
        }

        sale.CashAmount = roundedCash;
        sale.CardAmount = roundedCard;
        sale.TransferAmount = roundedTransfer;
        sale.ChangeAmount = RoundCurrency(totalTendered - sale.Total);
        sale.PaymentMethod = ResolvePaymentMethod(roundedCash, roundedCard, roundedTransfer);

        var knownProfits = sale._items.Where(i => i.Profit.HasValue).Select(i => i.Profit!.Value).ToList();
        sale.TotalProfit = knownProfits.Count > 0
            ? RoundCurrency(knownProfits.Sum())
            : null;

        return Result.Success(sale);
    }

    private static PaymentMethod ResolvePaymentMethod(decimal cash, decimal card, decimal transfer)
    {
        var usedMethods = (cash > 0m ? 1 : 0) + (card > 0m ? 1 : 0) + (transfer > 0m ? 1 : 0);
        if (usedMethods > 1)
        {
            return PaymentMethod.Mixed;
        }

        if (card > 0m)
        {
            return PaymentMethod.Card;
        }

        if (transfer > 0m)
        {
            return PaymentMethod.Transfer;
        }

        return PaymentMethod.Cash;
    }

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
