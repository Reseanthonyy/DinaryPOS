using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Domain.Common;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class ShrinkageReportViewModelTests
{
    [Fact]
    public async Task LoadChartAndTable_ShouldDefaultToThisMonthBuildDualAxesSupportTopSelectorSortAndYearPreset()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
        var repo = new FakeShrinkageReportRepository();

        for (var i = 1; i <= 28; i++)
        {
            repo.Products.Add(new ShrinkageReportProductDto(
                ProductId: Guid.CreateVersion7(),
                ProductName: $"Producto {i:00}",
                Barcode: $"7509{i:D4}",
                UnitSymbol: "pz",
                IsProductActive: i != 28,
                TotalQuantity: i,
                TotalCost: i * 10m,
                HasMissingCost: i == 1));
        }

        var vm = new ShrinkageReportViewModel(new GetShrinkageReportHandler(repo), timeProvider: clock);

        Assert.True(vm.IsChartTab);
        Assert.True(vm.IsMonthSelected);
        Assert.True(vm.IsTop15Selected);
        Assert.Equal("Costo ↓", vm.CostHeader);

        await vm.LoadAsync();

        // Summary & dual-axis chart defaults (Top 15)
        Assert.Equal(28, vm.ProductsCount);
        Assert.Equal("406", vm.TotalUnitsText);
        Assert.Equal("$4,060.00", vm.TotalCostText);
        Assert.True(vm.HasItemsWithoutCost);
        Assert.True(vm.HasChartData);

        Assert.Equal(2, vm.ShrinkageSeries.Length);
        var costSeries = Assert.IsType<LineSeries<decimal>>(vm.ShrinkageSeries[0]);
        var qtySeries = Assert.IsType<LineSeries<decimal>>(vm.ShrinkageSeries[1]);
        Assert.Equal(0, costSeries.ScalesYAt);
        Assert.Equal(1, qtySeries.ScalesYAt);
        Assert.Equal(15, ((decimal[])costSeries.Values!).Length);

        Assert.Equal(2, vm.YAxes.Length);
        var leftAxis = Assert.IsType<Axis>(vm.YAxes[0]);
        var rightAxis = Assert.IsType<Axis>(vm.YAxes[1]);
        Assert.Equal(0d, leftAxis.MinLimit);
        Assert.Equal(0d, rightAxis.MinLimit);
        Assert.Equal(AxisPosition.End, rightAxis.Position);

        // Switch Top selector to Top 25
        await vm.SetTopChartCountCommand.ExecuteAsync("25");
        Assert.True(vm.IsTop25Selected);
        costSeries = Assert.IsType<LineSeries<decimal>>(vm.ShrinkageSeries[0]);
        Assert.Equal(25, ((decimal[])costSeries.Values!).Length);

        // Switch to Tabla mermas & verify pagination + sorting + inactive badge
        vm.SelectTabCommand.Execute("table");
        Assert.True(vm.IsTableTab);
        Assert.Equal(25, vm.Rows.Count);
        Assert.Equal(28, vm.Pagination.TotalCount);
        Assert.Equal("Producto 28", vm.Rows[0].ProductName);
        Assert.True(vm.Rows[0].IsInactive);

        // Switch preset to Este año ("year") -> FromUtc is Jan 1 of 2026
        vm.SetDatePresetCommand.Execute("year");
        await Task.Delay(50);
        Assert.True(vm.IsYearSelected);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), repo.LastFilter?.FromUtc);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class FakeShrinkageReportRepository : IShrinkageRepository
    {
        public List<ShrinkageReportProductDto> Products { get; } = [];

        public ShrinkageReportFilter? LastFilter { get; private set; }

        public Task<ShrinkageReportResultDto> GetShrinkageReportAsync(
            ShrinkageReportFilter filter,
            PageRequest pageRequest,
            CancellationToken cancellationToken = default)
        {
            LastFilter = filter;
            var summary = new ShrinkageReportSummaryDto(
                Products.Count,
                Products.Sum(p => p.TotalQuantity),
                Products.Sum(p => p.TotalCost),
                Products.Count(p => p.HasMissingCost));

            var chartItems = Products
                .OrderByDescending(p => p.TotalCost)
                .Take(filter.TopChartCount)
                .ToList();

            IEnumerable<ShrinkageReportProductDto> sorted = (filter.SortBy, filter.SortDescending) switch
            {
                (ShrinkageReportSortBy.ProductName, false) => Products.OrderBy(p => p.ProductName),
                (ShrinkageReportSortBy.ProductName, true) => Products.OrderByDescending(p => p.ProductName),
                (ShrinkageReportSortBy.Quantity, false) => Products.OrderBy(p => p.TotalQuantity),
                (ShrinkageReportSortBy.Quantity, true) => Products.OrderByDescending(p => p.TotalQuantity),
                (_, false) => Products.OrderBy(p => p.TotalCost),
                _ => Products.OrderByDescending(p => p.TotalCost),
            };

            var list = sorted.ToList();
            var pageSize = pageRequest.NormalizedPageSize;
            var pageNum = pageRequest.NormalizedPageNumber;
            var items = pageSize is > 0
                ? list.Skip((pageNum - 1) * pageSize.Value).Take(pageSize.Value).ToList()
                : list;

            return Task.FromResult(new ShrinkageReportResultDto(
                summary,
                chartItems,
                new PagedResult<ShrinkageReportProductDto>(items, list.Count, pageNum, pageSize)));
        }

        public Task<PagedResult<ShrinkageCatalogProductDto>> GetCatalogPageAsync(ShrinkageCatalogFilter filter, PageRequest pageRequest, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ShrinkageCatalogProductDto?> FindActiveProductByBarcodeAsync(string barcode, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>> GetActiveProductsByIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ShrinkageListResultDto> GetShrinkagesPageAsync(ShrinkageListFilter filter, PageRequest pageRequest, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(SaveShrinkageRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<Result<SavedShrinkageDto>> CompleteDraftAsync(Guid shrinkageId, DateTimeOffset utcNow, Guid? userId = null, string? userNameSnapshot = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<Result> DeleteDraftAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }
}
