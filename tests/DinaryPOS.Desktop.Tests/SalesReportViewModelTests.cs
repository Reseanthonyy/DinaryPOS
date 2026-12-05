using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class SalesReportViewModelTests
{
    private static SaleDetailDto MakeDetail(decimal? totalProfit)
        => new(
            Id: Guid.CreateVersion7(),
            Folio: 1,
            FolioDisplay: "#000001",
            SoldAtUtc: DateTimeOffset.UtcNow,
            CustomerName: null,
            PaymentMethod: PaymentMethod.Cash,
            Status: SaleStatus.Completed,
            Subtotal: 50m,
            TaxTotal: 0m,
            DiscountTotal: 0m,
            Total: 50m,
            CashAmount: 50m,
            CardAmount: 0m,
            TransferAmount: 0m,
            ChangeAmount: 0m,
            RefundedAmount: 0m,
            TotalProfit: totalProfit,
            Notes: null,
            Items: []);

    [Theory]
    [InlineData(12.5, "$12.50")]
    [InlineData(0.0, "$0.00")]
    [InlineData(-5.25, "-$5.25")]
    public void FormatSignedCurrency_PositiveZeroAndNegative_ShouldFormatSignBeforeDollar(
        double rawValue,
        string expected)
    {
        var formatted = SalesReportViewModel.FormatSignedCurrency((decimal)rawValue);

        Assert.Equal(expected, formatted);
    }

    [Fact]
    public void SaleDetailViewModel_WithNegativeProfit_ShouldFlagNegativeAndFormatMinusBeforeDollar()
    {
        var lossDetail = new SaleDetailViewModel(MakeDetail(-15.50m), _ => { });
        Assert.True(lossDetail.IsProfitNegative);
        Assert.Equal("-$15.50", lossDetail.ProfitText);

        var gainDetail = new SaleDetailViewModel(MakeDetail(25m), _ => { });
        Assert.False(gainDetail.IsProfitNegative);
        Assert.Equal("$25.00", gainDetail.ProfitText);

        var nullDetail = new SaleDetailViewModel(MakeDetail(null), _ => { });
        Assert.False(nullDetail.IsProfitNegative);
        Assert.Equal("—", nullDetail.ProfitText);
    }

    [Fact]
    public void SaleDetailLineViewModel_WithPartialReturnOnActiveTicket_ShouldShowActiveAmountsAndBadge()
    {
        var dto = new SaleDetailItemDto(
            Id: Guid.CreateVersion7(),
            ProductName: "Café grano",
            BarcodeSnapshot: null,
            UnitSymbol: "pz",
            Quantity: 2m,
            ReturnedQuantity: 1m,
            UnitPrice: 100m,
            DiscountPercent: 10m,
            DiscountAmount: 20m,
            TaxRate: 16m,
            Subtotal: 180m,
            TaxAmount: 28.80m,
            LineTotal: 208.80m,
            Profit: 80m,
            IsReturned: false);

        var line = new SaleDetailLineViewModel(dto, isTicketCancelled: false, _ => { });

        Assert.Equal("1 pz", line.QuantityText);
        Assert.True(line.HasPartialReturn);
        Assert.Equal("Orig: 2 · Dev: 1 pz", line.PartialReturnBadgeText);
        Assert.Equal("-$10.00", line.DiscountText);
        Assert.Equal("$14.40", line.TaxText);
        Assert.Equal("$104.40", line.LineTotalText);
        Assert.True(line.CanReturn);
    }

    [Fact]
    public void SaleDetailLineViewModel_WhenFullyReturnedOnActiveTicketVsCancelledTicket_ShouldZeroActiveOrKeepAudit()
    {
        var dto = new SaleDetailItemDto(
            Id: Guid.CreateVersion7(),
            ProductName: "Café grano",
            BarcodeSnapshot: null,
            UnitSymbol: "pz",
            Quantity: 2m,
            ReturnedQuantity: 2m,
            UnitPrice: 100m,
            DiscountPercent: 10m,
            DiscountAmount: 20m,
            TaxRate: 16m,
            Subtotal: 180m,
            TaxAmount: 28.80m,
            LineTotal: 208.80m,
            Profit: 80m,
            IsReturned: true);

        var activeTicketLine = new SaleDetailLineViewModel(dto, isTicketCancelled: false, _ => { });
        Assert.Equal("0 pz", activeTicketLine.QuantityText);
        Assert.Equal("—", activeTicketLine.DiscountText);
        Assert.Equal("—", activeTicketLine.TaxText);
        Assert.Equal("$0.00", activeTicketLine.LineTotalText);
        Assert.False(activeTicketLine.HasPartialReturn);

        var cancelledTicketLine = new SaleDetailLineViewModel(dto, isTicketCancelled: true, _ => { });
        Assert.Equal("2 pz", cancelledTicketLine.QuantityText);
        Assert.Equal("-$20.00", cancelledTicketLine.DiscountText);
        Assert.Equal("$28.80", cancelledTicketLine.TaxText);
        Assert.Equal("$208.80", cancelledTicketLine.LineTotalText);
    }
}
