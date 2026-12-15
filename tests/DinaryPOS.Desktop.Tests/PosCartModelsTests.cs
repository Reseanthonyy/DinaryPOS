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
    public void Ticket_LineDiscountCustomerNotesAndClear_ShouldComputeAndResetCleanly()
    {
        var ticket = CreateTicket();
        var prod = MakeProduct("Café", "pz", salePrice: 100m, taxRate: 16m);
        ticket.AddOrIncrement(prod, 1m); // $100 + 16% = $116.00
        ticket.Lines[0].SetPriceAdjustment(100m, 10m); // $90 + 16% ($14.40) = $104.40

        ticket.AssignedCustomer = new CustomerLookupDto(Guid.CreateVersion7(), "María", "555", null);
        ticket.Notes = "Sin azúcar";

        Assert.Equal(10.00m, ticket.DiscountTotal);
        Assert.Equal(90.00m, ticket.Subtotal);
        Assert.Equal(14.40m, ticket.TaxTotal);
        Assert.Equal(104.40m, ticket.Total);
        Assert.True(ticket.HasCustomer);
        Assert.True(ticket.HasNotes);

        ticket.Clear();

        Assert.Empty(ticket.Lines);
        Assert.Equal(0m, ticket.DiscountTotal);
        Assert.Equal(0m, ticket.Total);
        Assert.False(ticket.HasCustomer);
        Assert.False(ticket.HasNotes);
        Assert.Equal("Vacío", ticket.TabBadgeText);
    }

    [Fact]
    public void Ticket_LastAddedLineRecencyAndPlusMinus_ShouldPromoteAndFallbackToPreviousLine()
    {
        var ticket = CreateTicket();
        var soda = MakeProduct("Refresco", "pz", salePrice: 20m);
        var chips = MakeProduct("Papas", "pz", salePrice: 15m);
        var beans = MakeProduct("Frijol", "kg", salePrice: 40m);

        Assert.False(ticket.HasLastAddedLine);
        Assert.False(ticket.IncrementLastAddedLine());
        Assert.False(ticket.DecrementLastAddedLine());

        ticket.AddOrIncrement(soda, 1m);
        ticket.AddOrIncrement(chips, 1m);
        Assert.Same(chips, ticket.LastAddedLine!.Product);

        // Re-adding soda promotes it to most recent
        ticket.AddOrIncrement(soda, 1m);
        Assert.Same(soda, ticket.LastAddedLine!.Product);
        Assert.Equal(2m, ticket.LastAddedLine.Quantity);

        // Increment/Decrement adjusts most recent line
        Assert.True(ticket.IncrementLastAddedLine());
        Assert.Equal(3m, ticket.LastAddedLine.Quantity);

        ticket.DecrementLastAddedLine();
        ticket.DecrementLastAddedLine();
        Assert.Equal(1m, ticket.LastAddedLine.Quantity);

        // Decrementing to 0 removes soda and falls back to chips
        ticket.DecrementLastAddedLine();
        Assert.Single(ticket.Lines);
        Assert.Same(chips, ticket.LastAddedLine!.Product);

        // Bulk line steps by 0.5 kg
        ticket.AddOrIncrement(beans, 0.5m);
        Assert.True(ticket.IncrementLastAddedLine());
        Assert.Equal(1.0m, ticket.LastAddedLine!.Quantity);

        // Clear resets recency tracking
        ticket.Clear();
        Assert.False(ticket.HasLastAddedLine);
        Assert.Null(ticket.LastAddedLine);
    }

    [Fact]
    public void Ticket_ReceivedCashLiveChange_ShouldComputeChangeMissingAndResetOnEmptyOrClear()
    {
        var ticket = CreateTicket();
        var eggs = MakeProduct("Huevo", "pz", salePrice: 36m);

        Assert.True(ticket.ShowLiveNeutralChange);
        Assert.False(ticket.ShowLiveChangeBadge);
        Assert.False(ticket.ShowLiveMissingBadge);

        ticket.AddOrIncrement(eggs, 1m);
        Assert.Equal(36m, ticket.Total);
        Assert.True(ticket.ShowLiveNeutralChange);

        // Customer hands $50 -> shows $14.00 change
        ticket.ReceivedCashText = "50";
        Assert.Equal(50m, ticket.ParsedReceivedCash);
        Assert.True(ticket.ShowLiveChangeBadge);
        Assert.False(ticket.ShowLiveMissingBadge);
        Assert.Equal(14.00m, ticket.LiveChangeAmount);
        Assert.Equal("Cambio: $14.00", ticket.LiveChangeText);

        // Customer hands $20 -> shows $16.00 missing
        ticket.ReceivedCashText = "20";
        Assert.False(ticket.ShowLiveChangeBadge);
        Assert.True(ticket.ShowLiveMissingBadge);
        Assert.Equal(16.00m, ticket.LiveMissingAmount);
        Assert.Equal("Faltan: $16.00", ticket.LiveMissingText);

        // Updating cart quantity updates live change/missing automatically
        ticket.ReceivedCashText = "100";
        Assert.Equal(64.00m, ticket.LiveChangeAmount);
        ticket.AddOrIncrement(eggs, 1m); // Total = $72
        Assert.Equal(28.00m, ticket.LiveChangeAmount);

        // Removing last line clears ReceivedCashText
        ticket.RemoveLine(ticket.Lines[0]);
        Assert.Equal(string.Empty, ticket.ReceivedCashText);
        Assert.True(ticket.ShowLiveNeutralChange);

        // Clear() also resets ReceivedCashText
        ticket.AddOrIncrement(eggs, 1m);
        ticket.ReceivedCashText = "50";
        ticket.Clear();
        Assert.Equal(string.Empty, ticket.ReceivedCashText);
        Assert.True(ticket.ShowLiveNeutralChange);
    }
}
