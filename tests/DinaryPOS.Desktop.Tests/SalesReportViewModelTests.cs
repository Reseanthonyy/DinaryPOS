using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Common;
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
        var formatted = CurrencyFormatting.FormatSignedCurrency((decimal)rawValue);

        Assert.Equal(expected, formatted);
        Assert.Equal(formatted, SalesReportViewModel.FormatSignedCurrency((decimal)rawValue));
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

    [Fact]
    public async Task SalesReportViewModel_PaginationSortingAndSplitDetailCancelReturnHandlers_ShouldPreserveFullSummary()
    {
        var fixedClock = new FixedReportTimeProvider(new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.Zero));
        var repo = new FakeSalesReportRepository();
        var toast = new FakeToastService();

        for (var i = 1; i <= 30; i++)
        {
            var saleId = Guid.CreateVersion7();
            var itemId = Guid.CreateVersion7();
            repo.Sales.Add(new SaleDetailDto(
                Id: saleId,
                Folio: i,
                FolioDisplay: $"#{i:D6}",
                SoldAtUtc: fixedClock.GetUtcNow().AddMinutes(i),
                CustomerName: $"Cliente {i:00}",
                PaymentMethod: PaymentMethod.Cash,
                Status: SaleStatus.Completed,
                Subtotal: i * 10m,
                TaxTotal: 0m,
                DiscountTotal: 0m,
                Total: i * 10m,
                CashAmount: i * 10m,
                CardAmount: 0m,
                TransferAmount: 0m,
                ChangeAmount: 0m,
                RefundedAmount: 0m,
                TotalProfit: i * 4m,
                Notes: null,
                Items:
                [
                    new SaleDetailItemDto(itemId, $"Producto {i:00}", null, "pz", 1m, 0m, i * 10m, null, 0m, null, i * 10m, 0m, i * 10m, i * 4m, false),
                ],
                UserName: "Rosa"));
        }

        var vm = new SalesReportViewModel(
            new GetSalesReportHandler(repo),
            new GetSaleDetailHandler(repo),
            new CancelSaleHandler(repo, fixedClock),
            new ReturnSaleItemHandler(repo, fixedClock),
            toast,
            timeProvider: fixedClock);

        await vm.LoadAsync();

        // 30 tickets -> sum of 10..300 = $4,650.00, profit = sum of 4..120 = $1,860.00
        Assert.Equal(30, vm.SalesCount);
        Assert.Equal(25, vm.Sales.Count);
        Assert.Equal(30, vm.Pagination.TotalCount);
        Assert.Equal(2, vm.Pagination.TotalPages);
        Assert.Equal("$4,650.00", vm.TotalSalesText);
        Assert.Equal("$1,860.00", vm.TotalProfitText);
        Assert.Equal("#000001", vm.Sales[0].FolioDisplay);

        // Next page -> rows 26..30, summary preserved
        vm.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(2, vm.Pagination.CurrentPage);
        Assert.Equal(5, vm.Sales.Count);
        Assert.Equal("$4,650.00", vm.TotalSalesText);
        Assert.Equal("#000030", vm.Sales[^1].FolioDisplay);

        // Sort by total (toggle ascending -> descending) resets to page 1 and shows #000030 first
        vm.SortByCommand.Execute("total");
        await Task.Delay(50);
        Assert.Equal("#000001", vm.Sales[0].FolioDisplay);

        vm.SortByCommand.Execute("total");
        await Task.Delay(50);
        Assert.Equal(1, vm.Pagination.CurrentPage);
        Assert.Equal("#000030", vm.Sales[0].FolioDisplay);

        // Open detail & return 1 item via split ReturnSaleItemHandler
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.Sales[0].ViewDetailCommand).ExecuteAsync(null);
        Assert.True(vm.IsDetailOpen);
        vm.SelectedDetail!.Items[0].ReturnCommand.Execute(null);
        Assert.True(vm.IsConfirmActionOpen);
        await vm.ConfirmReturnOrCancelCommand.ExecuteAsync(null);
        Assert.Single(repo.ReturnedItems);

        // Year date preset ("Este año")
        vm.SetDatePresetCommand.Execute("year");
        await Task.Delay(50);
        Assert.True(vm.IsYearSelected);
    }

    private sealed class FixedReportTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedReportTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
