using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Shrinkages.CompleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.Shrinkages;
using DinaryPOS.Infrastructure;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class ShrinkageIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ManualTimeProvider _clock;
    private readonly ServiceProvider _services;

    public ShrinkageIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-shrinkages-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        collection.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock));
        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        await _services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task ShrinkageLifecycle_ShouldUpdateStockAllowNegativeFreezeSnapshotsBlockInactiveAndReflectInReports()
    {
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var adminRes = await setupAdmin.HandleAsync(new SetupInitialAdminRequest(
            "Rosa Admin", "rosa", null, "Password1!", false));
        Assert.True(adminRes.IsSuccess);

        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();
        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();
        var completeDraft = _services.GetRequiredService<CompleteShrinkageDraftHandler>();
        var deleteDraft = _services.GetRequiredService<DeleteShrinkageDraftHandler>();
        var getShrinkages = _services.GetRequiredService<GetShrinkagesHandler>();
        var getDetail = _services.GetRequiredService<GetShrinkageDetailHandler>();
        var getCatalog = _services.GetRequiredService<GetShrinkageCatalogHandler>();
        var getReport = _services.GetRequiredService<GetShrinkageReportHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getDashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        var quesoId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Queso panela", null, null, "7501001", 2m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, 35m, 55m, null, null, null, null, false, []))).Value;

        var yogurtId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Yogurt fresa", null, null, "7501002", 10m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, 0m, 22m, null, null, null, null, false, []))).Value;

        var lecheId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Leche entera", null, null, "7501003", 8m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, 18m, 28m, null, null, null, null, false, []))).Value;

        // 1. Save draft: does NOT modify stock or reports
        var draft1 = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null, "Caducado vitrina", false,
            [new(quesoId, 5m), new(yogurtId, 2m)]));
        Assert.True(draft1.IsSuccess);
        Assert.Equal("#M00001", draft1.Value.FolioDisplay);
        Assert.Equal(ShrinkageStatus.Draft, draft1.Value.Status);

        var quesoMid = await getCatalog.FindByBarcodeAsync("7501001");
        Assert.Equal(2m, quesoMid!.CurrentStock);

        var emptyReport = await getReport.HandleAsync(new ShrinkageReportFilter(), new PageRequest(1, 25));
        Assert.Equal(0, emptyReport.Summary.ProductsCount);

        // 2. Update draft (replace items) & delete another draft
        var draft2 = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null, "Temporal", false, [new(lecheId, 1m)]));
        Assert.True(draft2.IsSuccess);
        Assert.True((await deleteDraft.HandleAsync(draft2.Value.ShrinkageId)).IsSuccess);

        var updatedDraft = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            draft1.Value.ShrinkageId, "Caducado vitrina actualizado", false,
            [new(quesoId, 5m), new(yogurtId, 3m)]));
        Assert.True(updatedDraft.IsSuccess);

        // 3. Soft-delete yogurt -> completing draft1 must block until removed
        Assert.True((await setActive.HandleAsync(yogurtId, false)).IsSuccess);
        var blockedComplete = await completeDraft.HandleAsync(draft1.Value.ShrinkageId);
        Assert.True(blockedComplete.IsFailure);
        Assert.Equal("Shrinkage.InactiveProduct", blockedComplete.Error.Code);

        // Restore yogurt, complete draft1 -> stock of queso becomes 2 - 5 = -3 (negative allowed!)
        Assert.True((await setActive.HandleAsync(yogurtId, true)).IsSuccess);
        var completed1 = await completeDraft.HandleAsync(draft1.Value.ShrinkageId);
        Assert.True(completed1.IsSuccess);
        Assert.Equal(ShrinkageStatus.Completed, completed1.Value.Status);
        Assert.Equal(8m, completed1.Value.TotalUnits);
        Assert.Equal(175.00m, completed1.Value.TotalCost); // 5 * 35 + 3 * 0
        Assert.Equal(1, completed1.Value.ItemsWithoutCostCount);

        // Cannot delete completed shrinkage
        var deleteCompleted = await deleteDraft.HandleAsync(draft1.Value.ShrinkageId);
        Assert.True(deleteCompleted.IsFailure);
        Assert.Equal("Shrinkage.CannotDeleteCompleted", deleteCompleted.Error.Code);

        var quesoAfter = (await getProductById.HandleAsync(quesoId))!;
        var yogurtAfter = (await getProductById.HandleAsync(yogurtId))!;
        Assert.Equal(-3m, quesoAfter.CurrentStock);
        Assert.Equal(7m, yogurtAfter.CurrentStock);

        // 4. Modify product price/cost AND soft-delete yogurt afterwards -> completed detail keeps frozen snapshots!
        Assert.True((await saveProduct.UpdateAsync(quesoId, new SaveProductRequest(
            "Queso panela", null, null, "7501001", -3m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, 99m, 150m, null, null, null, null, false, []))).IsSuccess);
        Assert.True((await setActive.HandleAsync(yogurtId, false)).IsSuccess);

        var frozenDetail = await getDetail.HandleAsync(draft1.Value.ShrinkageId);
        Assert.NotNull(frozenDetail);
        Assert.Equal(2, frozenDetail!.Items.Count);
        var quesoLine = Assert.Single(frozenDetail.Items, i => i.ProductId == quesoId);
        Assert.Equal(35m, quesoLine.UnitCostSnapshot);
        Assert.Equal(55m, quesoLine.UnitSalePriceSnapshot);
        Assert.Equal(175m, quesoLine.LineTotalCost);
        var yogurtLine = Assert.Single(frozenDetail.Items, i => i.ProductId == yogurtId);
        Assert.Null(yogurtLine.UnitCostSnapshot);
        Assert.False(yogurtLine.IsProductActive);

        // 5. Add a second completed shrinkage in another month (2026-11) to verify date filtering & aggregation
        _clock.SetUtc(new DateTimeOffset(2026, 11, 15, 16, 0, 0, TimeSpan.Zero));
        var novCompleted = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null, "Envase roto nov", true,
            [new(lecheId, 2m), new(quesoId, 1m)]));
        Assert.True(novCompleted.IsSuccess);

        // Date filter in Completed list: Dec only vs inverted range vs all
        var decList = await getShrinkages.GetCompletedPageAsync(
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero),
            null,
            new PageRequest(1, 25));
        Assert.Equal(1, decList.Page.TotalCount);
        Assert.Equal(175m, decList.TotalCost);

        var invertedList = await getShrinkages.GetCompletedPageAsync(
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            null,
            new PageRequest(1, 25));
        Assert.Equal(0, invertedList.Page.TotalCount);
        Assert.Equal(0m, invertedList.TotalCost);

        // Report aggregation across all dates: queso (5*35 + 1*99 = 274, qty 6), leche (2*18 = 36, qty 2), yogurt (0, qty 3, inactive)
        var allReport = await getReport.HandleAsync(
            new ShrinkageReportFilter(TopChartCount: 2, SortBy: ShrinkageReportSortBy.Cost, SortDescending: true),
            new PageRequest(1, 2));
        Assert.Equal(3, allReport.Summary.ProductsCount);
        Assert.Equal(11m, allReport.Summary.TotalUnits);
        Assert.Equal(310m, allReport.Summary.TotalCost);
        Assert.Equal(1, allReport.Summary.ItemsWithoutCostCount);
        Assert.Equal(2, allReport.ChartItems.Count);
        Assert.Equal("Queso panela", allReport.ChartItems[0].ProductName);
        Assert.Equal(274m, allReport.ChartItems[0].TotalCost);
        Assert.Equal(2, allReport.TablePage.Items.Count);
        Assert.Equal(3, allReport.TablePage.TotalCount);

        // Sales report untouched, Dashboard inventory value only counts positive stock (leche 6 * 18 = 108)
        var salesReport = await getSalesReport.HandleAsync(new SalesReportFilter());
        Assert.Equal(0, salesReport.Summary.ActiveTicketsCount);

        _clock.SetUtc(new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));
        var dash = await getDashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(108m, dash.InventoryValueAtCost);

        // Monthly profit includes 2026-12 (-$175) and 2026-11 (-$135)
        var monthly = await getMonthlyProfit.HandleAsync();
        Assert.Equal(2, monthly.Rows.Count);
        Assert.Equal(175m, monthly.Rows[0].ShrinkagesTotal);
        Assert.Equal(-175m, monthly.Rows[0].NetProfit);
        Assert.Equal(135m, monthly.Rows[1].ShrinkagesTotal);
        Assert.Equal(-135m, monthly.Rows[1].NetProfit);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public ManualTimeProvider(DateTimeOffset initialUtc) => _utcNow = initialUtc;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public void SetUtc(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
