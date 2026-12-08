using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Navigation;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class DashboardViewModelTests
{
    private sealed class FakeDashboardRepository : IDashboardRepository
    {
        public DashboardPeriod? LastRequestedPeriod { get; private set; }

        public int CallCount { get; private set; }

        public Func<DashboardPeriod, DashboardSummaryDto> Builder { get; set; } = CreateSampleSummary;

        public Task<DashboardSummaryDto> GetSummaryAsync(
            DashboardPeriod period,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastRequestedPeriod = period;
            CallCount++;
            return Task.FromResult(Builder(period));
        }
    }

    private sealed class FakeNavigationService : INavigationService
    {
        public PageViewModelBase? CurrentPage => null;

        public event EventHandler<PageViewModelBase>? CurrentPageChanged
        {
            add { }
            remove { }
        }

        public List<Type> NavigatedTypes { get; } = [];

        public void NavigateTo(Type pageViewModelType) => NavigatedTypes.Add(pageViewModelType);

        public void NavigateTo<TViewModel>() where TViewModel : PageViewModelBase
            => NavigateTo(typeof(TViewModel));
    }

    private static DashboardSummaryDto CreateSampleSummary(DashboardPeriod period) => new(
        Period: period,
        PeriodRangeLabel: period == DashboardPeriod.Last7Days ? "Últimos 7 días" : "Hoy · 08 dic 2026",
        SalesTotal: 2540.50m,
        PreviousPeriodSalesTotal: 2000.00m,
        SalesChangePercent: 27.0m,
        SalesTicketsCount: 18,
        AverageTicket: 141.14m,
        GrossProfitTotal: 710.25m,
        GrossMarginPercent: 31.5m,
        ItemsWithoutCostCount: 1,
        ExpensesTotal: 350.00m,
        ExpensesCount: 2,
        ShrinkageCostLossTotal: 45.00m,
        InventoryValueAtCost: 18420.00m,
        ActiveProductsCount: 120,
        LowStockTotalCount: 2,
        PeriodPurchasesTotal: 1100.00m,
        CashFlowSeries:
        [
            new DashboardCashFlowPointDto("08h", "08:00 – 08:59", 540.50m, 0m),
            new DashboardCashFlowPointDto("12h", "12:00 – 12:59", 2000.00m, 1100.00m),
        ],
        LowStockItems:
        [
            new DashboardLowStockItemDto(Guid.NewGuid(), "Leche 1L", "7501", "pz", "Lala", 0m, 5m, 14m, true),
            new DashboardLowStockItemDto(Guid.NewGuid(), "Huevo 1kg", "7502", "kg", null, 2m, 4m, 9m, false),
        ],
        TopProducts:
        [
            new DashboardTopProductDto(Guid.NewGuid(), "Coca-Cola 600ml", "pz", 30m, 600m, 180m),
        ]);

    private static (DashboardViewModel ViewModel, FakeDashboardRepository Repo, FakeNavigationService Nav) CreateHarness()
    {
        var repo = new FakeDashboardRepository();
        var handler = new GetDashboardSummaryHandler(repo);
        var nav = new FakeNavigationService();
        var vm = new DashboardViewModel(handler, nav);
        return (vm, repo, nav);
    }

    [Fact]
    public async Task LoadAsync_PopulatesKpisChartSeriesAndActionableLists()
    {
        var (vm, repo, _) = CreateHarness();

        await vm.LoadAsync();

        Assert.Equal(1, repo.CallCount);
        Assert.Equal("$2,540.50", vm.SalesTotalText);
        Assert.Contains("+27.0%", vm.SalesTrendText);
        Assert.True(vm.IsSalesTrendPositive);
        Assert.Equal("31.5%", vm.GrossMarginPercentText);
        Assert.True(vm.HasMarginWarning);
        Assert.Equal("$350.00", vm.ExpensesTotalText);
        Assert.Equal("$18,420.00", vm.InventoryValueText);
        Assert.True(vm.HasChartActivity);
        Assert.Equal(2, vm.CashFlowSeries.Length);
        Assert.Equal(2, vm.LowStockItems.Count);
        Assert.Equal("Agotado", vm.LowStockItems[0].StatusBadgeText);
        Assert.Equal("Stock bajo", vm.LowStockItems[1].StatusBadgeText);
        Assert.Single(vm.TopProducts);
        Assert.True(vm.HasTopProducts);
    }

    [Fact]
    public async Task SelectPeriodCommand_UpdatesActivePeriodAndReloads()
    {
        var (vm, repo, _) = CreateHarness();
        await vm.LoadAsync();

        await vm.SelectPeriodCommand.ExecuteAsync("week");

        Assert.Equal(DashboardPeriod.Last7Days, vm.SelectedPeriod);
        Assert.True(vm.IsWeekSelected);
        Assert.False(vm.IsTodaySelected);
        Assert.Equal(DashboardPeriod.Last7Days, repo.LastRequestedPeriod);
        Assert.Equal(2, repo.CallCount);
    }

    [Fact]
    public void NavigateCommands_RouteToExpectedModules()
    {
        var (vm, _, nav) = CreateHarness();

        vm.NavigateToSalesReportCommand.Execute(null);
        vm.NavigateToPurchasesCommand.Execute(null);
        vm.NavigateToInventoryCommand.Execute(null);
        vm.NavigateToExpensesCommand.Execute(null);

        Assert.Equal(
            [
                typeof(SalesReportViewModel),
                typeof(PurchasesHubViewModel),
                typeof(ProductsHubViewModel),
                typeof(ExpensesHubViewModel),
            ],
            nav.NavigatedTypes);
    }

    [Fact]
    public async Task ApplyThemeColors_SwitchesChartPaintsWithoutError()
    {
        var (vm, _, _) = CreateHarness();
        await vm.LoadAsync();

        vm.ApplyThemeColors(isDarkTheme: true);
        Assert.Equal(2, vm.CashFlowSeries.Length);
        Assert.Single(vm.XAxes);
        Assert.Single(vm.YAxes);

        vm.ApplyThemeColors(isDarkTheme: false);
        Assert.Equal(2, vm.CashFlowSeries.Length);
    }
}
