using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class SaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);

    private static SaleItemDraft MakeDraft(
        string name = "Producto",
        decimal qty = 1m,
        decimal unitPrice = 20m,
        decimal? purchasePrice = 10m,
        decimal? taxRate = null,
        decimal? discountPercent = null,
        Guid? productId = null)
        => new(
            ProductId: productId ?? Guid.CreateVersion7(),
            ProductName: name,
            BarcodeSnapshot: null,
            UnitSymbol: "pz",
            Quantity: qty,
            UnitPrice: unitPrice,
            PurchasePriceSnapshot: purchasePrice,
            AppliedWholesale: false,
            TaxRate: taxRate,
            DiscountPercent: discountPercent);

    [Fact]
    public void Create_WithMixedProfitAndTax_ShouldComputeTotalsChangeAndNetProfit()
    {
        var drafts = new[]
        {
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
            MakeDraft("Aceite 1L", qty: 2m, unitPrice: 45m, purchasePrice: 35m),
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
    public void Create_WithLineDiscountCustomerAndNotes_ShouldComputeExactTotals()
    {
        var drafts = new[]
        {
            MakeDraft("Café soluble", qty: 2m, unitPrice: 50m, purchasePrice: 30m, discountPercent: 10m),
        };

        var result = Sale.Create(
            folio: 4,
            soldAtUtc: Now,
            itemDrafts: drafts,
            cashAmount: 100m,
            cardAmount: 0m,
            transferAmount: 0m,
            customerId: Guid.CreateVersion7(),
            customerNameSnapshot: "Doña Rosa",
            notes: "Entregar en bolsa doble");

        Assert.True(result.IsSuccess);
        var sale = result.Value;
        Assert.Equal(90.00m, sale.Subtotal);
        Assert.Equal(10.00m, sale.DiscountTotal);
        Assert.Equal(90.00m, sale.Total);
        Assert.Equal(10.00m, sale.ChangeAmount);
        Assert.Equal(30.00m, sale.TotalProfit);
        Assert.Equal("Doña Rosa", sale.CustomerNameSnapshot);
        Assert.Equal("Entregar en bolsa doble", sale.Notes);
    }

    [Fact]
    public void Create_WithInvalidInputs_ShouldRejectExpectedErrorCodes()
    {
        var validDrafts = new[] { MakeDraft() };

        Assert.Equal("Sale.InvalidFolio", Sale.Create(0, Now, validDrafts, 20m, 0m, 0m).Error.Code);
        Assert.Equal("Sale.EmptyItems", Sale.Create(1, Now, [], 20m, 0m, 0m).Error.Code);
        Assert.Equal("Sale.NegativePayment", Sale.Create(1, Now, validDrafts, -1m, 0m, 0m).Error.Code);
        Assert.Equal("Sale.NegativePayment", Sale.Create(1, Now, validDrafts, 20m, -1m, 0m).Error.Code);
        Assert.Equal("Sale.NotesTooLong", Sale.Create(1, Now, validDrafts, 20m, 0m, 0m, notes: new string('N', 501)).Error.Code);
    }

    [Fact]
    public void Create_WithInvalidLineItemDraft_ShouldRejectBeforeCreatingSale()
    {
        Assert.Equal("SaleItem.MissingProduct", Sale.Create(1, Now, [MakeDraft(productId: Guid.Empty)], 20m, 0m, 0m).Error.Code);
        Assert.Equal("SaleItem.EmptyName", Sale.Create(1, Now, [MakeDraft(name: "  ")], 20m, 0m, 0m).Error.Code);
        Assert.Equal("SaleItem.InvalidQuantity", Sale.Create(1, Now, [MakeDraft(qty: 0m)], 20m, 0m, 0m).Error.Code);
        Assert.Equal("SaleItem.InvalidPrice", Sale.Create(1, Now, [MakeDraft(unitPrice: -1m)], 20m, 0m, 0m).Error.Code);
        Assert.Equal("SaleItem.InvalidDiscount", Sale.Create(1, Now, [MakeDraft(discountPercent: 101m)], 20m, 0m, 0m).Error.Code);
    }

    [Fact]
    public void Create_WhenNonCashExceedsTotal_ShouldFailValidation()
    {
        // Card $60 on $50 total must fail (cannot refund card excess as cash change)
        var result = Sale.Create(
            folio: 5,
            soldAtUtc: Now,
            itemDrafts: [MakeDraft(qty: 1m, unitPrice: 50m)],
            cashAmount: 0m,
            cardAmount: 60m,
            transferAmount: 0m);

        Assert.True(result.IsFailure);
        Assert.Equal("Sale.ExcessNonCashPayment", result.Error.Code);
    }

    [Fact]
    public void Create_WithMixedCashAndCardGivingCashChange_ShouldSucceed()
    {
        // Card $50 + Cash $50 on $80 total -> Card <= Total, Cash covers remaining $30 with $20 change
        var result = Sale.Create(
            folio: 6,
            soldAtUtc: Now,
            itemDrafts: [MakeDraft(qty: 1m, unitPrice: 80m)],
            cashAmount: 50m,
            cardAmount: 50m,
            transferAmount: 0m);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentMethod.Mixed, result.Value.PaymentMethod);
        Assert.Equal(20m, result.Value.ChangeAmount);
    }

    [Theory]
    [InlineData(0, 50, 0, PaymentMethod.Card)]
    [InlineData(0, 0, 50, PaymentMethod.Transfer)]
    public void Create_WithSingleNonCashMethod_ShouldResolvePaymentMethod(
        decimal cash,
        decimal card,
        decimal transfer,
        PaymentMethod expectedMethod)
    {
        var result = Sale.Create(7, Now, [MakeDraft(unitPrice: 50m)], cash, card, transfer);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedMethod, result.Value.PaymentMethod);
        Assert.Equal(0m, result.Value.ChangeAmount);
    }

    [Fact]
    public void Create_WithExactQuickPayAndFullLineDiscount_ShouldSetZeroTotalAndExactCash()
    {
        var result = Sale.Create(
            folio: 8,
            soldAtUtc: Now,
            itemDrafts: [MakeDraft(qty: 1m, unitPrice: 30m, purchasePrice: 20m, discountPercent: 100m)],
            cashAmount: 0m,
            cardAmount: 0m,
            transferAmount: 0m,
            isExactCashPayment: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, result.Value.Total);
        Assert.Equal(30m, result.Value.DiscountTotal);
        Assert.Equal(0m, result.Value.CashAmount);
        Assert.Equal(0m, result.Value.ChangeAmount);
        Assert.Equal(PaymentMethod.Cash, result.Value.PaymentMethod);
    }

    [Fact]
    public void Create_WithUncostedAndCostedItems_ShouldComputeProfitOnlyFromKnownCosts()
    {
        // Costed item: Subtotal $20, Cost $10 (profit $10)
        // Uncosted item: Subtotal $80, Cost null (ignored in profit)
        var result = Sale.Create(
            folio: 9,
            soldAtUtc: Now,
            itemDrafts:
            [
                MakeDraft("Con costo", qty: 1m, unitPrice: 20m, purchasePrice: 10m),
                MakeDraft("Sin costo", qty: 1m, unitPrice: 80m, purchasePrice: null),
            ],
            cashAmount: 100m,
            cardAmount: 0m,
            transferAmount: 0m);

        Assert.True(result.IsSuccess);
        Assert.Equal(100m, result.Value.Total);
        Assert.Equal(10.00m, result.Value.TotalProfit);
    }

    [Fact]
    public void ReturnItem_LastActiveItem_ShouldCancelTicketAndNotDoubleRefund()
    {
        var prodA = Guid.CreateVersion7();
        var prodB = Guid.CreateVersion7();
        var sale = Sale.Create(
            folio: 10,
            soldAtUtc: Now,
            itemDrafts:
            [
                MakeDraft("Coca 3L", qty: 2m, unitPrice: 50m, purchasePrice: 35m, productId: prodA),
                MakeDraft("Papas", qty: 1m, unitPrice: 20m, purchasePrice: 12m, productId: prodB),
            ],
            cashAmount: 150m,
            cardAmount: 0m,
            transferAmount: 0m).Value;

        var itemA = sale.Items.Single(i => i.ProductId == prodA);
        var itemB = sale.Items.Single(i => i.ProductId == prodB);

        // Return Coca 3L ($100)
        var r1 = sale.ReturnItem(itemA.Id, Now.AddMinutes(5));
        Assert.True(r1.IsSuccess);
        Assert.False(r1.Value.TicketCancelled);
        Assert.Equal(2m, r1.Value.QuantityRestored);
        Assert.Equal(100m, sale.RefundedAmount);
        Assert.Equal(20m, sale.Total);
        Assert.Equal(8m, sale.TotalProfit);

        // Returning same item twice must fail
        var dup = sale.ReturnItem(itemA.Id, Now.AddMinutes(6));
        Assert.Equal("SaleItem.AlreadyReturned", dup.Error.Code);

        // Returning unknown item must fail
        var missing = sale.ReturnItem(Guid.CreateVersion7(), Now.AddMinutes(6));
        Assert.Equal("SaleItem.NotFound", missing.Error.Code);

        // Return last remaining item -> cancels ticket and adds remaining $20
        var r2 = sale.ReturnItem(itemB.Id, Now.AddMinutes(10));
        Assert.True(r2.IsSuccess);
        Assert.True(r2.Value.TicketCancelled);
        Assert.Equal(SaleStatus.Cancelled, sale.Status);
        Assert.Equal(Now.AddMinutes(10), sale.CancelledAtUtc);
        Assert.Equal(120m, sale.RefundedAmount);

        // Cannot return or cancel once ticket is cancelled
        Assert.Equal("Sale.AlreadyCancelled", sale.ReturnItem(itemB.Id, Now.AddMinutes(11)).Error.Code);
        Assert.Equal("Sale.AlreadyCancelled", sale.Cancel(Now.AddMinutes(11)).Error.Code);
    }

    [Fact]
    public void Cancel_WithSameProductAcrossTwoLinesAndOneAlreadyReturned_ShouldAggregateRemainingStockOnly()
    {
        var sodaId = Guid.CreateVersion7();
        var breadId = Guid.CreateVersion7();
        var sale = Sale.Create(
            folio: 11,
            soldAtUtc: Now,
            itemDrafts:
            [
                MakeDraft("Refresco", qty: 2m, unitPrice: 20m, productId: sodaId),
                MakeDraft("Refresco desc", qty: 1m, unitPrice: 20m, discountPercent: 10m, productId: sodaId),
                MakeDraft("Pan", qty: 1m, unitPrice: 15m, productId: breadId),
            ],
            cashAmount: 100m,
            cardAmount: 0m,
            transferAmount: 0m).Value;

        var breadLine = sale.Items.Single(i => i.ProductId == breadId);
        Assert.True(sale.ReturnItem(breadLine.Id, Now.AddMinutes(1)).IsSuccess);

        var cancelResult = sale.Cancel(Now.AddMinutes(2));
        Assert.True(cancelResult.IsSuccess);
        var restores = cancelResult.Value;

        Assert.False(restores.ContainsKey(breadId));
        Assert.Equal(3m, restores[sodaId]);
        Assert.Equal(SaleStatus.Cancelled, sale.Status);
    }

    [Fact]
    public void ReturnItem_PartialQuantityIntegerAndFractional_ShouldRecalculateTotalsAndGuardExcess()
    {
        var cocaId = Guid.CreateVersion7();
        var eggId = Guid.CreateVersion7();
        var sale = Sale.Create(
            folio: 12,
            soldAtUtc: Now,
            itemDrafts:
            [
                MakeDraft("Coca 3L", qty: 2m, unitPrice: 50m, purchasePrice: 35m, productId: cocaId),
                new SaleItemDraft(eggId, "Huevo", null, "kg", 1m, 48m, 36m, false, null),
            ],
            cashAmount: 200m,
            cardAmount: 0m,
            transferAmount: 0m).Value;

        var cocaLine = sale.Items.Single(i => i.ProductId == cocaId);
        var eggLine = sale.Items.Single(i => i.ProductId == eggId);

        // Return 1 of 2 Cocas ($50 refunded, 1 Coca + 1kg Egg remain = $98)
        var r1 = sale.ReturnItem(cocaLine.Id, Now.AddMinutes(2), quantityToReturn: 1m);
        Assert.True(r1.IsSuccess);
        Assert.False(r1.Value.TicketCancelled);
        Assert.Equal(1m, r1.Value.QuantityRestored);
        Assert.Equal(1m, cocaLine.ReturnedQuantity);
        Assert.Equal(1m, cocaLine.ActiveQuantity);
        Assert.False(cocaLine.IsReturned);
        Assert.Equal(98m, sale.Total);
        Assert.Equal(50m, sale.RefundedAmount);
        Assert.Equal(27m, sale.TotalProfit); // (50-35)*1 + (48-36)*1 = 15 + 12

        // Returning 1.5 Cocas when only 1 remains must fail
        var tooMany = sale.ReturnItem(cocaLine.Id, Now.AddMinutes(3), quantityToReturn: 1.5m);
        Assert.Equal("SaleItem.ReturnExceedsQuantity", tooMany.Error.Code);

        // Returning 0 must fail
        var zero = sale.ReturnItem(cocaLine.Id, Now.AddMinutes(3), quantityToReturn: 0m);
        Assert.Equal("SaleItem.InvalidReturnQuantity", zero.Error.Code);

        // Return fractional 0.25 kg of Huevo ($12 refunded -> $86 remains, total refunded $62)
        var r2 = sale.ReturnItem(eggLine.Id, Now.AddMinutes(4), quantityToReturn: 0.25m);
        Assert.True(r2.IsSuccess);
        Assert.Equal(0.25m, r2.Value.QuantityRestored);
        Assert.Equal(0.75m, eggLine.ActiveQuantity);
        Assert.Equal(86m, sale.Total);
        Assert.Equal(62m, sale.RefundedAmount);

        // Cancel remaining ticket: restores ONLY remaining 1 Coca and 0.75 kg Huevo, total refunded = $148
        var cancel = sale.Cancel(Now.AddMinutes(5));
        Assert.True(cancel.IsSuccess);
        Assert.Equal(1m, cancel.Value[cocaId]);
        Assert.Equal(0.75m, cancel.Value[eggId]);
        Assert.Equal(148m, sale.RefundedAmount);
        Assert.Equal(SaleStatus.Cancelled, sale.Status);
    }

    [Fact]
    public void Create_AndPartialReturn_WhenPurchasePriceIsZero_ShouldTreatAsMissingCostWithNullProfit()
    {
        var pricedId = Guid.CreateVersion7();
        var zeroCostId = Guid.CreateVersion7();

        var saleResult = Sale.Create(
            folio: 10,
            soldAtUtc: Now,
            itemDrafts:
            [
                MakeDraft("Producto con costo", qty: 2m, unitPrice: 20m, purchasePrice: 10m, productId: pricedId),
                MakeDraft("Producto costo cero", qty: 1m, unitPrice: 15m, purchasePrice: 0m, productId: zeroCostId),
            ],
            cashAmount: 55m,
            cardAmount: 0m,
            transferAmount: 0m);

        Assert.True(saleResult.IsSuccess);
        var sale = saleResult.Value;
        var pricedLine = sale.Items.Single(i => i.ProductId == pricedId);
        var zeroCostLine = sale.Items.Single(i => i.ProductId == zeroCostId);

        Assert.Equal(20.00m, pricedLine.Profit);
        Assert.Null(zeroCostLine.Profit);
        Assert.Equal(20.00m, sale.TotalProfit);

        // Partial return on pricedLine keeps zeroCostLine Profit == null
        var ret = sale.ReturnItem(pricedLine.Id, Now.AddMinutes(5), quantityToReturn: 1m);
        Assert.True(ret.IsSuccess);
        Assert.Equal(35.00m, sale.Total);
        Assert.Equal(10.00m, sale.TotalProfit);
        Assert.Null(zeroCostLine.Profit);
    }
}
