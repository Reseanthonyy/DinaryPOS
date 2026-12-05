using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Desktop.Features.Pos;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class PosCartModelsTests
{
    private static PosProductDto MakeProduct(
        string name = "Refresco",
        string unitSymbol = "pz",
        decimal salePrice = 20m,
        decimal? wholesaleMinQty = null,
        decimal? wholesalePrice = null,
        decimal? taxRate = null)
        => new(
            Id: Guid.CreateVersion7(),
            Name: name,
            Barcode: null,
            UnitSymbol: unitSymbol,
            CurrentStock: 10m,
            SalePrice: salePrice,
            WholesaleMinQuantity: wholesaleMinQty,
            WholesalePrice: wholesalePrice,
            TaxRate: taxRate,
            ImagePath: null,
            ImageAbsolutePath: null);

    private static PosTicketTab CreateTicket(int number = 1)
        => new(
            number: number,
            onSelect: _ => { },
            onClose: _ => { },
            onEditLineQuantity: _ => { },
            onEditLinePrice: _ => { });

    [Fact]
    public void Ticket_AddOrIncrement_ShouldAlwaysMergeSameProductPreservingEditedPrice()
    {
        var ticket = CreateTicket();
        var prod = MakeProduct(salePrice: 25m, wholesaleMinQty: 3m, wholesalePrice: 20m);

        ticket.AddOrIncrement(prod, 1m);
        ticket.AddOrIncrement(prod, 1m);
        Assert.Single(ticket.Lines);
        Assert.Equal(2m, ticket.Lines[0].Quantity);
        Assert.Equal(50m, ticket.Total);

        // Apply custom price ($10) to line 0 -> next scan of same product merges into that same line at $10
        ticket.Lines[0].SetPriceAdjustment(customUnitPrice: 10m, discountPercent: null);
        Assert.Equal(20m, ticket.Lines[0].LineTotal);

        ticket.AddOrIncrement(prod, 1m);
        Assert.Single(ticket.Lines);
        Assert.Equal(3m, ticket.Lines[0].Quantity);
        Assert.Equal(10m, ticket.Lines[0].EffectiveUnitPrice);
        Assert.Equal(30m, ticket.Total);
    }

    [Fact]
    public void CartLine_WholesaleThresholdAndIncrementDecrement_ShouldStepByUnitAndRemoveAtZero()
    {
        var ticket = CreateTicket();
        var pieceProd = MakeProduct("Galleta", "pz", salePrice: 10m, wholesaleMinQty: 3m, wholesalePrice: 8m);
        var bulkProd = MakeProduct("Huevo", "kg", salePrice: 48m);

        ticket.AddOrIncrement(pieceProd, 2m);
        var pieceLine = ticket.Lines[0];
        Assert.False(pieceLine.AppliedWholesale);
        Assert.Equal(10m, pieceLine.EffectiveUnitPrice);

        // Step +1 triggers wholesale (qty 3 >= 3)
        pieceLine.IncrementCommand.Execute(null);
        Assert.Equal(3m, pieceLine.Quantity);
        Assert.True(pieceLine.AppliedWholesale);
        Assert.Equal(8m, pieceLine.EffectiveUnitPrice);
        Assert.Equal(24m, pieceLine.LineTotal);

        // Bulk line steps by 0.5 kg and removes when decrement reaches <= 0
        ticket.AddOrIncrement(bulkProd, 0.5m);
        var bulkLine = ticket.Lines[1];
        bulkLine.IncrementCommand.Execute(null);
        Assert.Equal(1.0m, bulkLine.Quantity);
        bulkLine.DecrementCommand.Execute(null);
        Assert.Equal(0.5m, bulkLine.Quantity);
        bulkLine.DecrementCommand.Execute(null);
        Assert.DoesNotContain(bulkLine, ticket.Lines);
    }

    [Fact]
    public void Ticket_AdjustmentsCustomerNotesAndClear_ShouldComputeAndResetCleanly()
    {
        var ticket = CreateTicket();
        var prod = MakeProduct("Café", "pz", salePrice: 100m, taxRate: 16m);
        ticket.AddOrIncrement(prod, 1m); // LinesTotal = 116.00

        ticket.IsTicketDiscountPercent = true;
        ticket.TicketDiscountValue = 10m; // 10% of 116 = 11.60 -> remaining 104.40
        ticket.TipAmount = 5.60m; // 110.00
        ticket.IsBankCommissionPercent = true;
        ticket.BankCommissionValue = 5m; // 5% of 104.40 = 5.22 -> Total 115.22
        ticket.AssignedCustomer = new CustomerLookupDto(Guid.CreateVersion7(), "María", "555", null);
        ticket.Notes = "Sin azúcar";

        Assert.Equal(11.60m, ticket.TicketDiscountAmount);
        Assert.Equal(5.22m, ticket.BankCommissionAmount);
        Assert.Equal(115.22m, ticket.Total);
        Assert.True(ticket.HasCustomer);
        Assert.True(ticket.HasNotes);

        ticket.Clear();

        Assert.Empty(ticket.Lines);
        Assert.Equal(0m, ticket.Total);
        Assert.Equal(0m, ticket.TicketDiscountAmount);
        Assert.Equal(0m, ticket.TipAmount);
        Assert.Equal(0m, ticket.BankCommissionAmount);
        Assert.False(ticket.HasCustomer);
        Assert.False(ticket.HasNotes);
        Assert.Equal("Vacío", ticket.TabBadgeText);
    }
}
