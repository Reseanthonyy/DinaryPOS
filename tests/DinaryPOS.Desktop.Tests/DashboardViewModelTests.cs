using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Navigation;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class DashboardViewModelTests
{
    private sealed class FakeDashboardRepository : IDashboardRepository
    {
        public DashboardPeriod? LastRequestedPeriod { get; private set; }

        public DashboardPeriod? LastRequestedChartPeriod { get; private set; }

        public int CallCount { get; private set; }

        public Func<DashboardPeriod, DashboardPeriod, DashboardSummaryDto> Builder { get; set; } = CreateSampleSummary;

        public Task<DashboardSummaryDto> GetSummaryAsync(
            DashboardPeriod period,
            DashboardPeriod chartPeriod,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastRequestedPeriod = period;
            LastRequestedChartPeriod = chartPeriod;
            CallCount++;
            return Task.FromResult(Builder(period, chartPeriod));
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

    private static DashboardSummaryDto CreateSampleSummary(DashboardPeriod period, DashboardPeriod chartPeriod) => new(
        Period: period,
        ChartPeriod: chartPeriod,
        PeriodRangeLabel: period == DashboardPeriod.Last7Days ? "Últimos 7 días" : "Hoy · 08 dic 2026",
        CurrentMonthName: "diciembre",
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
        InventoryValueAtCost: 18420.00m,
        ActiveProductsCount: 120,
        LowStockTotalCount: 2,
        ChartSalesTotal: 1371.00m,
        ChartCostOfGoodsSold: 1058.00m,
        ChartGrossProfitTotal: 313.00m,
        ChartGrossMarginPercent: 22.8m,
        ProfitabilitySeries:
        [
            new DashboardProfitabilityPointDto("01", "01 dic 2026", 540.50m, 400.00m, 140.50m, 26.0m),
            new DashboardProfitabilityPointDto("02", "02 dic 2026", 830.50m, 658.00m, 172.50m, 20.8m),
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
    public async Task LoadAsync_DefaultsToTodayKpisAndThisMonthChart_PopulatesCardsAndSeries()
    {
        var (vm, repo, _) = CreateHarness();

        Assert.Equal(DashboardPeriod.Today, vm.SelectedPeriod);
        Assert.Equal(DashboardPeriod.ThisMonth, vm.SelectedChartPeriod);
        Assert.True(vm.IsTodaySelected);
        Assert.True(vm.IsChartMonthSelected);

        await vm.LoadAsync();

        Assert.Equal(1, repo.CallCount);
        Assert.Equal(DashboardPeriod.Today, repo.LastRequestedPeriod);
        Assert.Equal(DashboardPeriod.ThisMonth, repo.LastRequestedChartPeriod);
        Assert.Equal("Ventas de hoy", vm.SalesCardTitle);
        Assert.Equal("Gastos de diciembre", vm.ExpensesCardTitle);
        Assert.Equal("$2,540.50", vm.SalesTotalText);
        Assert.Contains("+27.0%", vm.SalesTrendText);
        Assert.True(vm.IsSalesTrendPositive);
        Assert.Equal("31.5%", vm.GrossMarginPercentText);
        Assert.True(vm.HasMarginWarning);
        Assert.Equal("$350.00", vm.ExpensesTotalText);
        Assert.Equal("$18,420.00", vm.InventoryValueText);
        Assert.Equal("Ventas: $1,371.00 · Costo: $1,058.00 · Utilidad: $313.00 (22.8%)", vm.ChartSummaryText);
        Assert.True(vm.HasChartActivity);
        Assert.Equal(2, vm.ProfitabilitySeries.Length);
        Assert.Equal(2, vm.LowStockItems.Count);
        Assert.Equal("Agotado", vm.LowStockItems[0].StatusBadgeText);
        Assert.Equal("Stock bajo", vm.LowStockItems[1].StatusBadgeText);
        Assert.Single(vm.TopProducts);
        Assert.True(vm.HasTopProducts);
    }

    [Fact]
    public async Task SelectPeriodAndSelectChartPeriod_OperateIndependently()
    {
        var (vm, repo, _) = CreateHarness();
        await vm.LoadAsync();

        await vm.SelectPeriodCommand.ExecuteAsync("week");

        Assert.Equal(DashboardPeriod.Last7Days, vm.SelectedPeriod);
        Assert.Equal(DashboardPeriod.ThisMonth, vm.SelectedChartPeriod);
        Assert.Equal("Ventas (7 días)", vm.SalesCardTitle);
        Assert.True(vm.IsWeekSelected);
        Assert.True(vm.IsChartMonthSelected);
        Assert.Equal(DashboardPeriod.Last7Days, repo.LastRequestedPeriod);
        Assert.Equal(DashboardPeriod.ThisMonth, repo.LastRequestedChartPeriod);

        await vm.SelectChartPeriodCommand.ExecuteAsync("today");

        Assert.Equal(DashboardPeriod.Last7Days, vm.SelectedPeriod);
        Assert.Equal(DashboardPeriod.Today, vm.SelectedChartPeriod);
        Assert.True(vm.IsChartTodaySelected);
        Assert.Equal(DashboardPeriod.Last7Days, repo.LastRequestedPeriod);
        Assert.Equal(DashboardPeriod.Today, repo.LastRequestedChartPeriod);
        Assert.Equal(3, repo.CallCount);
    }

    [Fact]
    public void NavigateCommands_RouteToExpectedModules()
    {
        var (vm, _, nav) = CreateHarness();

        vm.NavigateToSalesReportCommand.Execute(null);
        vm.NavigateToProfitByProductCommand.Execute(null);
        vm.NavigateToBusinessIntelligenceCommand.Execute(null);
        vm.NavigateToExpensesCommand.Execute(null);

        Assert.Equal(
            [
                typeof(SalesReportViewModel),
                typeof(ProfitByProductReportViewModel),
                typeof(BusinessIntelligenceHubViewModel),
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
        Assert.Equal(2, vm.ProfitabilitySeries.Length);

        vm.ApplyThemeColors(isDarkTheme: false);
        Assert.Equal(2, vm.ProfitabilitySeries.Length);
    }
}
