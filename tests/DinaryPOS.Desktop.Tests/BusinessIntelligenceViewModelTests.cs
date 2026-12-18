using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class BusinessIntelligenceViewModelTests
{
    private sealed class FakeBiRepository : IBusinessIntelligenceRepository
    {
        public SmartRestockFilter? LastRestockFilter { get; private set; }
        public AbcAnalysisFilter? LastAbcFilter { get; private set; }
        public DeadStockFilter? LastDeadStockFilter { get; private set; }
        public BiPeriod? LastPatternsPeriod { get; private set; }

        public Task<SmartRestockResultDto> GetSmartRestockAsync(
            SmartRestockFilter filter,
            PageRequest page,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastRestockFilter = filter;
            return Task.FromResult(new SmartRestockResultDto(
                Items:
                [
                    new SmartRestockRowDto(
                        ProductId: Guid.NewGuid(),
                        Name: "Cheetos Torciditos",
                        Barcode: "7501001",
                        UnitSymbol: "pz",
                        SupplierName: "Sabritas",
                        CategoryName: "Botanas",
                        CurrentStock: 2m,
                        MinStock: 5m,
                        PurchasePrice: 12m,
                        SoldLast30Days: 30m,
                        DailyDemand: 1m,
                        DaysOfCoverage: 2m,
                        SuggestedOrderQty: 5m,
                        EstimatedOrderCost: 60m,
                        GrossProfitLast30Days: 180m,
                        IsDesynchronized: false,
                        IsOutOfStock: false,
                        StatusLabel: "Urgente"),
                ],
                TotalCount: 1,
                AllCount: 3,
                RestockCount: 2,
                ReviewCount: 1,
                TotalEstimatedCost: 60m));
        }

        public Task<AbcAnalysisResultDto> GetAbcAnalysisAsync(
            AbcAnalysisFilter filter,
            PageRequest page,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastAbcFilter = filter;
            return Task.FromResult(new AbcAnalysisResultDto(
                Items:
                [
                    new AbcProductRowDto(
                        ProductId: Guid.NewGuid(),
                        Name: "Coca-Cola 600ml",
                        Barcode: "7501055",
                        UnitSymbol: "pz",
                        SupplierName: "FEMSA",
                        CategoryName: "Bebidas",
                        UnitsSold: 120m,
                        SalesSubtotal: 2000m,
                        GrossProfit: 600m,
                        CurrentStock: 40m,
                        SharePercent: 72.5m,
                        CumulativePercent: 72.5m,
                        AbcClass: "A"),
                ],
                TotalCount: 1,
                TotalProductsCount: 10,
                TotalMetricValue: 827.58m,
                ClassA: new AbcClassSummaryDto(2, 79.0m, 653.79m),
                ClassB: new AbcClassSummaryDto(3, 15.0m, 124.14m),
                ClassC: new AbcClassSummaryDto(5, 6.0m, 49.65m),
                ProductsWithoutCostCount: 1));
        }

        public Task<DeadStockResultDto> GetDeadStockAsync(
            DeadStockFilter filter,
            PageRequest page,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastDeadStockFilter = filter;
            return Task.FromResult(new DeadStockResultDto(
                Items:
                [
                    new DeadStockRowDto(
                        ProductId: Guid.NewGuid(),
                        Name: "Cinta Aislante",
                        Barcode: "750999",
                        UnitSymbol: "pz",
                        SupplierName: null,
                        CategoryName: "Ferretería",
                        CurrentStock: 8m,
                        PurchasePrice: 15m,
                        SalePrice: 28m,
                        TrappedCapital: 120m,
                        CreatedAtUtc: new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero),
                        LastSaleAtUtc: new DateTimeOffset(2026, 9, 10, 0, 0, 0, TimeSpan.Zero),
                        DaysSinceLastSale: 89),
                ],
                TotalCount: 1,
                TotalTrappedCapital: 120m,
                TotalUnits: 8m,
                ProductsWithoutCostCount: 0));
        }

        public Task<SalesPatternsDto> GetSalesPatternsAsync(
            BiPeriod period,
            DateTimeOffset localNow,
            CancellationToken cancellationToken = default)
        {
            LastPatternsPeriod = period;
            return Task.FromResult(new SalesPatternsDto(
                Period: period,
                PeriodLabel: "Últimos 30 días",
                TotalSales: 4500m,
                TotalTickets: 30,
                AverageTicket: 150m,
                BusiestDayLabel: "Sábado",
                BusiestDaySales: 1400m,
                BusiestDayTickets: 9,
                PeakHourLabel: "13:00–13:59",
                PeakHourSales: 900m,
                PeakHourTickets: 6,
                ByWeekday:
                [
                    new(1, "Lunes", "Lun", 500m, 4, 125m),
                    new(6, "Sábado", "Sáb", 1400m, 9, 155.56m),
                ],
                ByHour:
                [
                    new(10, "10h", "10:00–10:59", 400m, 3, 133.33m),
                    new(13, "13h", "13:00–13:59", 900m, 6, 150m),
                ]));
        }
    }

    private static (BusinessIntelligenceHubViewModel Hub, SmartRestockViewModel Restock, AbcAnalysisViewModel Abc, DeadStockViewModel Dead, SalesPatternsViewModel Patterns, FakeBiRepository Repo) CreateHarness()
    {
        var repo = new FakeBiRepository();
        var restock = new SmartRestockViewModel(new GetSmartRestockHandler(repo));
        var abc = new AbcAnalysisViewModel(new GetAbcAnalysisHandler(repo));
        var dead = new DeadStockViewModel(new GetDeadStockHandler(repo));
        var patterns = new SalesPatternsViewModel(new GetSalesPatternsHandler(repo));
        var hub = new BusinessIntelligenceHubViewModel(restock, abc, dead, patterns);
        return (hub, restock, abc, dead, patterns, repo);
    }

    [Fact]
    public void HubViewModel_SwitchesBetweenFourTabs()
    {
        var (hub, restock, abc, dead, patterns, _) = CreateHarness();

        Assert.True(hub.IsRestockTab);
        Assert.Same(restock, hub.ActiveContentViewModel);

        hub.SelectTabCommand.Execute("abc");
        Assert.True(hub.IsAbcTab);
        Assert.Same(abc, hub.ActiveContentViewModel);

        hub.SelectTabCommand.Execute("deadstock");
        Assert.True(hub.IsDeadStockTab);
        Assert.Same(dead, hub.ActiveContentViewModel);

        hub.SelectTabCommand.Execute("patterns");
        Assert.True(hub.IsPatternsTab);
        Assert.Same(patterns, hub.ActiveContentViewModel);
    }

    [Fact]
    public async Task SmartRestockViewModel_LoadsAndChangesHorizonAndStatusFilters()
    {
        var (_, restock, _, _, _, repo) = CreateHarness();

        await restock.RefreshAsync();

        Assert.True(restock.Is7DaysSelected);
        Assert.True(restock.IsAllStatusSelected);
        Assert.Single(restock.Items);
        Assert.Equal("Todos (3)", restock.AllStatusChipText);
        Assert.Equal("Por resurtir (2)", restock.RestockStatusChipText);
        Assert.Equal("Revisar conteo (1)", restock.ReviewStatusChipText);
        Assert.Equal("$60.00", restock.TotalEstimatedCostText);

        restock.SetCoverageDaysCommand.Execute("14");
        restock.SetStatusFilterCommand.Execute("review");
        await restock.RefreshAsync();

        Assert.True(restock.Is14DaysSelected);
        Assert.True(restock.IsReviewStatusSelected);
        Assert.Equal(14, repo.LastRestockFilter!.CoverageDays);
        Assert.Equal(SmartRestockStatusFilter.ReviewCount, repo.LastRestockFilter.StatusFilter);
    }

    [Fact]
    public async Task AbcAnalysisViewModel_LoadsParetoSummaryAndTogglesMetricAndClass()
    {
        var (_, _, abc, _, _, repo) = CreateHarness();

        await abc.RefreshAsync();

        Assert.True(abc.IsGrossProfitMetric);
        Assert.True(abc.Is30DaysSelected);
        Assert.True(abc.ShowMissingCostBanner);
        Assert.Single(abc.Items);
        Assert.Equal("2 productos", abc.ClassACountText);

        abc.SetMetricCommand.Execute("sales");
        abc.SetClassFilterCommand.Execute("A");
        await abc.RefreshAsync();

        Assert.True(abc.IsSalesMetric);
        Assert.False(abc.ShowMissingCostBanner);
        Assert.True(abc.IsClassASelected);
        Assert.Equal(AbcMetric.Sales, repo.LastAbcFilter!.Metric);
        Assert.Equal(AbcClassFilter.A, repo.LastAbcFilter.ClassFilter);
    }

    [Fact]
    public async Task DeadStockAndSalesPatternsViewModels_PopulateMetricsAndChartSeries()
    {
        var (_, _, _, dead, patterns, repo) = CreateHarness();

        await dead.RefreshAsync();
        Assert.True(dead.Is60DaysSelected);
        Assert.Single(dead.Items);
        Assert.Equal("$120.00", dead.TotalTrappedCapitalText);

        dead.SetInactivityDaysCommand.Execute("90");
        await dead.RefreshAsync();
        Assert.Equal(90, repo.LastDeadStockFilter!.InactivityDays);

        await patterns.RefreshAsync();
        Assert.Equal("Sábado", patterns.BusiestDayTitle);
        Assert.Equal("13:00–13:59", patterns.PeakHourTitle);
        Assert.Equal("$4,500.00", patterns.TotalSalesText);
        Assert.Single(patterns.WeekdaySeries);
        Assert.Single(patterns.HourSeries);

        patterns.SetPeriodCommand.Execute("year");
        await patterns.RefreshAsync();
        Assert.Equal(BiPeriod.ThisYear, repo.LastPatternsPeriod);
    }
}
