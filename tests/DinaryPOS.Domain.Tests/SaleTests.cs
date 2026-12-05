using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class SaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithMixedProfitAndTax_ShouldComputeTotalsChangeAndNetProfit()
    {
        var drafts = new[]
        {
            // Cost $10, Sale $20 + 16% IVA ($3.20) -> Qty 2 => Subtotal $40, Tax $6.40, LineTotal $46.40, Profit $20
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Refresco 600ml",
                BarcodeSnapshot: "75000001",
                UnitSymbol: "pz",
                Quantity: 2m,
                UnitPrice: 20m,
                PurchasePriceSnapshot: 10m,
                AppliedWholesale: false,
                TaxRate: 16m),
            // Cost $17, Sale $17 (break-even charcoal) -> Profit $0.00
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Carbón",
                BarcodeSnapshot: null,
                UnitSymbol: "pz",
                Quantity: 1m,
                UnitPrice: 17m,
                PurchasePriceSnapshot: 17m,
                AppliedWholesale: false,
                TaxRate: null),
            // No purchase price -> Profit null (does not inflate total profit)
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Bolsa",
                BarcodeSnapshot: null,
                UnitSymbol: "pz",
                Quantity: 1m,
                UnitPrice: 2m,
                PurchasePriceSnapshot: null,
                AppliedWholesale: false,
                TaxRate: null),
        };

        var result = Sale.Create(
            folio: 1,
            soldAtUtc: Now,
            itemDrafts: drafts,
            cashAmount: 100m,
            cardAmount: 0m,
            transferAmount: 0m);

        Assert.True(result.IsSuccess);
        var sale = result.Value;
        Assert.Equal("#000001", sale.FolioDisplay);
        Assert.Equal(59.00m, sale.Subtotal);
        Assert.Equal(6.40m, sale.TaxTotal);
        Assert.Equal(65.40m, sale.Total);
        Assert.Equal(34.60m, sale.ChangeAmount);
        Assert.Equal(PaymentMethod.Cash, sale.PaymentMethod);
        Assert.Equal(20.00m, sale.TotalProfit);
        Assert.Null(sale.Items.Single(i => i.ProductName == "Bolsa").Profit);
        Assert.Equal(0.00m, sale.Items.Single(i => i.ProductName == "Carbón").Profit);
    }

    [Fact]
    public void Create_WithInsufficientPayment_ShouldFailValidation()
    {
        var drafts = new[]
        {
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Huevo",
                BarcodeSnapshot: null,
                UnitSymbol: "kg",
                Quantity: 0.8333m,
                UnitPrice: 48m,
                PurchasePriceSnapshot: 38m,
                AppliedWholesale: false,
                TaxRate: null),
        };

        var result = Sale.Create(
            folio: 2,
            soldAtUtc: Now,
            itemDrafts: drafts,
            cashAmount: 30m,
            cardAmount: 0m,
            transferAmount: 0m);

        Assert.True(result.IsFailure);
        Assert.Equal("Sale.InsufficientPayment", result.Error.Code);
    }

    [Fact]
    public void Create_WithMixedPayment_ShouldResolveMixedMethodAndZeroChange()
    {
        var drafts = new[]
        {
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Aceite 1L",
                BarcodeSnapshot: null,
                UnitSymbol: "pz",
                Quantity: 2m,
                UnitPrice: 45m,
                PurchasePriceSnapshot: 35m,
                AppliedWholesale: false,
                TaxRate: null),
        };

        var result = Sale.Create(
            folio: 3,
            soldAtUtc: Now,
            itemDrafts: drafts,
            cashAmount: 40m,
            cardAmount: 50m,
            transferAmount: 0m);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentMethod.Mixed, result.Value.PaymentMethod);
        Assert.Equal(0m, result.Value.ChangeAmount);
        Assert.Equal(20m, result.Value.TotalProfit);
    }

    [Fact]
    public void Create_WithLineDiscountTicketDiscountTipCommissionAndNotes_ShouldComputeExactTotals()
    {
        var drafts = new[]
        {
            // 2 * $50 = $100 gross, 10% line discount (-$10) => $90 subtotal, $0 IVA
            new SaleItemDraft(
                ProductId: Guid.CreateVersion7(),
                ProductName: "Café soluble",
                BarcodeSnapshot: null,
                UnitSymbol: "pz",
                Quantity: 2m,
                UnitPrice: 50m,
                PurchasePriceSnapshot: 30m,
                AppliedWholesale: false,
                TaxRate: null,
                DiscountPercent: 10m),
        };

        // LinesTotal $90 - TicketDiscount $5 + Tip $10 + BankCommission $3.50 = $98.50
        var result = Sale.Create(
            folio: 4,
            soldAtUtc: Now,
            itemDrafts: drafts,
            cashAmount: 100m,
            cardAmount: 0m,
            transferAmount: 0m,
            ticketDiscountAmount: 5m,
            tipAmount: 10m,
            bankCommissionAmount: 3.50m,
            customerId: Guid.CreateVersion7(),
            customerNameSnapshot: "Doña Rosa",
            notes: "Entregar en bolsa doble");

        Assert.True(result.IsSuccess);
        var sale = result.Value;
        Assert.Equal(90.00m, sale.Subtotal);
        Assert.Equal(15.00m, sale.DiscountTotal);
        Assert.Equal(5.00m, sale.TicketDiscountAmount);
        Assert.Equal(10.00m, sale.TipAmount);
        Assert.Equal(3.50m, sale.BankCommissionAmount);
        Assert.Equal(98.50m, sale.Total);
        Assert.Equal(1.50m, sale.ChangeAmount);
        Assert.Equal(25.00m, sale.TotalProfit); // $90 - $60 cost - $5 ticket discount
        Assert.Equal("Doña Rosa", sale.CustomerNameSnapshot);
        Assert.Equal("Entregar en bolsa doble", sale.Notes);
    }
}
