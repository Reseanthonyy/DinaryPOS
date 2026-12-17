using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Shrinkages.CompleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Features.Shrinkages;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Shrinkages;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class ShrinkagesHubViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    private static Product MakeProduct(
        string name,
        string? barcode,
        decimal stock,
        decimal? purchasePrice,
        decimal salePrice = 25m,
        Guid? supplierId = null)
        => Product.Create(
            new ProductData(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: stock,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: purchasePrice,
                SalePrice: salePrice,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                ImagePath: null),
            Now).Value;

    private static (
        ShrinkagesHubViewModel Hub,
        ShrinkageDraftsViewModel Drafts,
        ShrinkageCreateViewModel Create,
        CompletedShrinkagesViewModel Completed,
        FakeInventoryRepository InventoryRepo,
        FakeSupplierRepository SupplierRepo,
        FakeShrinkageRepository ShrinkageRepo,
        FakeToastService Toast) CreateHarness(TimeProvider? timeProvider = null)
    {
        var clock = timeProvider ?? new FixedTimeProvider(Now);
        var inventoryRepo = new FakeInventoryRepository();
        var supplierRepo = new FakeSupplierRepository();
        var shrinkageRepo = new FakeShrinkageRepository(inventoryRepo, supplierRepo);
        var toast = new FakeToastService();

        var getCatalog = new GetShrinkageCatalogHandler(shrinkageRepo);
        var getSuppliers = new GetSuppliersHandler(supplierRepo);
        var getShrinkages = new GetShrinkagesHandler(shrinkageRepo);
        var getDetail = new GetShrinkageDetailHandler(shrinkageRepo);
        var saveShrinkage = new SaveShrinkageHandler(shrinkageRepo, clock);
        var completeDraft = new CompleteShrinkageDraftHandler(shrinkageRepo, clock);
        var deleteDraft = new DeleteShrinkageDraftHandler(shrinkageRepo);

        var drafts = new ShrinkageDraftsViewModel(getShrinkages, getDetail, completeDraft, deleteDraft, toast);
        var create = new ShrinkageCreateViewModel(getCatalog, getSuppliers, getDetail, saveShrinkage, toast);
        var completed = new CompletedShrinkagesViewModel(getShrinkages, getDetail, clock);
        var hub = new ShrinkagesHubViewModel(drafts, create, completed);

        return (hub, drafts, create, completed, inventoryRepo, supplierRepo, shrinkageRepo, toast);
    }

    [Fact]
    public async Task Create_PaginationScannerAutoSaveAndComplete_ShouldWorkEndToEnd()
    {
        var (hub, drafts, create, completed, inventoryRepo, supplierRepo, shrinkageRepo, toast) = CreateHarness();

        var lalaId = Guid.CreateVersion7();
        supplierRepo.Suppliers.Add(new SupplierListItemDto(lalaId, "Lala", null, null, null, null, 28));

        for (var i = 1; i <= 30; i++)
        {
            inventoryRepo.Products.Add(MakeProduct(
                $"Yogurt {i:00}",
                $"75030{i:0000}",
                stock: i == 1 ? 2m : 10m,
                purchasePrice: i == 2 ? null : 14m,
                salePrice: 24m,
                supplierId: i <= 28 ? lalaId : null));
        }

        // Completed tab defaults to "Este mes"
        Assert.True(completed.IsMonthSelected);

        drafts.NewShrinkageCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.True(hub.IsCreatingShrinkage);
        Assert.False(hub.ShowTabStrip);
        Assert.Equal(25, create.VisibleRows.Count);
        Assert.Equal(2, create.Pagination.TotalPages);

        // Capturing 5 units on Yogurt 01 (stock 2) flags projected negative stock hint
        create.VisibleRows[0].QuantityText = "5";
        Assert.True(create.VisibleRows[0].IsCaptured);
        Assert.True(create.VisibleRows[0].WillResultInNegativeStock);
        Assert.Equal("Quedará en -3 pz", create.VisibleRows[0].ProjectedStockHint);
        Assert.True(hub.HasPendingAutoSaveDraft);

        // Scan Yogurt 30 (from page 2) in barcode mode -> focuses single row without toast
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        await create.SubmitScannedBarcodeAsync("750300030");
        Assert.Null(toast.Message);
        Assert.True(create.IsScannerFocusedView);
        var scanned = Assert.Single(create.VisibleRows);
        Assert.Equal("Yogurt 30", scanned.Name);
        Assert.Equal("1", scanned.QuantityText);

        // Auto-save draft silently (simulating window close / logout)
        await hub.AutoSavePendingDraftAsync();
        Assert.False(hub.HasPendingAutoSaveDraft);
        var savedDraft = Assert.Single(shrinkageRepo.Shrinkages);
        Assert.Equal(ShrinkageStatus.Draft, savedDraft.Status);
        Assert.Equal("#M00001", savedDraft.FolioDisplay);

        // Complete shrinkage -> deducts stock (Yogurt 01 -> -3, Yogurt 30 -> 9) and moves to Completed tab
        create.RequestCompleteCommand.Execute(null);
        Assert.True(create.IsCompleteConfirmOpen);
        await create.ConfirmCompleteCommand.ExecuteAsync(null);

        Assert.False(hub.IsCreatingShrinkage);
        Assert.True(hub.IsCompletedTab);
        Assert.Equal(-3m, inventoryRepo.Products.First(p => p.Name == "Yogurt 01").CurrentStock);
        Assert.Equal(9m, inventoryRepo.Products.First(p => p.Name == "Yogurt 30").CurrentStock);

        // Completed tab lists #M00001 and opens detail modal with Cantidad, Producto, Precio, Costo, Total
        await completed.LoadAsync();
        var row = Assert.Single(completed.Shrinkages);
        Assert.Equal("#M00001", row.FolioDisplay);
        Assert.Equal("$84.00", row.TotalCostText); // (5 + 1) * 14

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)row.ViewDetailCommand).ExecuteAsync(null);
        Assert.True(completed.IsDetailOpen);
        Assert.Equal(2, completed.SelectedDetail!.Items.Count);
        Assert.Equal("$24.00", completed.SelectedDetail.Items[0].SalePriceText);
        Assert.Equal("$14.00", completed.SelectedDetail.Items[0].UnitCostText);

        // Switch completed date preset to Este año ("year")
        completed.SetDatePresetCommand.Execute("year");
        Assert.True(completed.IsYearSelected);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class FakeShrinkageRepository : IShrinkageRepository
    {
        private readonly FakeInventoryRepository _inventory;
        private readonly FakeSupplierRepository _suppliers;

        public FakeShrinkageRepository(FakeInventoryRepository inventory, FakeSupplierRepository suppliers)
        {
            _inventory = inventory;
            _suppliers = suppliers;
        }

        public List<Shrinkage> Shrinkages { get; } = [];

        public Task<PagedResult<ShrinkageCatalogProductDto>> GetCatalogPageAsync(
            ShrinkageCatalogFilter filter,
            PageRequest pageRequest,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<Product> query = _inventory.Products.Where(p => p.IsActive);
            if (filter.WithoutSupplierOnly)
            {
                query = query.Where(p => p.SupplierId == null);
            }
            else if (filter.SupplierId.HasValue)
            {
                query = query.Where(p => p.SupplierId == filter.SupplierId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                query = query.Where(p => p.Name.Contains(filter.SearchText, StringComparison.OrdinalIgnoreCase)
                    || (p.Barcode?.Contains(filter.SearchText, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            var ordered = query.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var pageSize = pageRequest.NormalizedPageSize;
            var pageNum = pageRequest.NormalizedPageNumber;
            var items = pageSize is > 0
                ? ordered.Skip((pageNum - 1) * pageSize.Value).Take(pageSize.Value).Select(ToCatalogDto).ToList()
                : ordered.Select(ToCatalogDto).ToList();

            return Task.FromResult(new PagedResult<ShrinkageCatalogProductDto>(items, ordered.Count, pageNum, pageSize));
        }

        public Task<ShrinkageCatalogProductDto?> FindActiveProductByBarcodeAsync(string barcode, CancellationToken cancellationToken = default)
        {
            var p = _inventory.Products.FirstOrDefault(x => x.IsActive && string.Equals(x.Barcode, barcode, StringComparison.OrdinalIgnoreCase));
            return Task.FromResult(p is null ? null : ToCatalogDto(p));
        }

        public Task<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>> GetActiveProductsByIdsAsync(
            IReadOnlyCollection<Guid> productIds,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto> dict = _inventory.Products
                .Where(p => p.IsActive && productIds.Contains(p.Id))
                .ToDictionary(p => p.Id, ToCatalogDto);
            return Task.FromResult(dict);
        }

        public Task<ShrinkageListResultDto> GetShrinkagesPageAsync(
            ShrinkageListFilter filter,
            PageRequest pageRequest,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<Shrinkage> query = Shrinkages.Where(s => s.Status == filter.Status);
            if (filter.Status == ShrinkageStatus.Completed)
            {
                if (filter.FromUtc.HasValue)
                {
                    query = query.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= filter.FromUtc.Value);
                }

                if (filter.ToUtc.HasValue)
                {
                    query = query.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) <= filter.ToUtc.Value);
                }
            }

            var list = query.OrderByDescending(s => s.CompletedAtUtc ?? s.UpdatedAtUtc).ToList();
            var summaries = list.Select(s => new ShrinkageSummaryDto(
                s.Id,
                s.Folio,
                s.FolioDisplay,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                s.CompletedAtUtc,
                s.Notes,
                s.Items.Count,
                s.TotalUnits,
                s.TotalCost,
                s.ItemsWithoutCostCount,
                s.UserNameSnapshot)).ToList();

            var page = new PagedResult<ShrinkageSummaryDto>(summaries, summaries.Count, 1, pageRequest.NormalizedPageSize);
            return Task.FromResult(new ShrinkageListResultDto(page, list.Sum(x => x.TotalUnits), list.Sum(x => x.TotalCost), list.Sum(x => x.ItemsWithoutCostCount)));
        }

        public Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
        {
            var s = Shrinkages.FirstOrDefault(x => x.Id == shrinkageId);
            if (s is null)
            {
                return Task.FromResult<ShrinkageDetailDto?>(null);
            }

            var items = s.Items
                .OrderBy(i => i.ProductName, StringComparer.OrdinalIgnoreCase)
                .Select(i => new ShrinkageDetailItemDto(
                    i.Id,
                    i.ProductId,
                    i.ProductName,
                    i.BarcodeSnapshot,
                    i.SupplierNameSnapshot,
                    i.UnitSymbol,
                    i.Quantity,
                    i.UnitSalePriceSnapshot,
                    i.UnitCostSnapshot,
                    i.LineTotalCost,
                    _inventory.Products.Any(p => p.Id == i.ProductId && p.IsActive)))
                .ToList();

            return Task.FromResult<ShrinkageDetailDto?>(new ShrinkageDetailDto(
                s.Id,
                s.Folio,
                s.FolioDisplay,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                s.CompletedAtUtc,
                s.Notes,
                s.TotalUnits,
                s.TotalCost,
                s.ItemsWithoutCostCount,
                items,
                s.UserNameSnapshot));
        }

        public Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(
            SaveShrinkageRequest request,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            var drafts = request.Items.Select(i =>
            {
                var p = _inventory.Products.First(x => x.Id == i.ProductId);
                return new ShrinkageItemDraft(p.Id, p.Name, p.Barcode, GetSupplierName(p.SupplierId), "pz", i.Quantity, p.SalePrice, p.PurchasePrice);
            }).ToList();

            Shrinkage s;
            if (request.ShrinkageId.HasValue)
            {
                s = Shrinkages.First(x => x.Id == request.ShrinkageId.Value);
                s.UpdateDraft(request.Notes, drafts, utcNow, request.UserId, request.UserNameSnapshot);
            }
            else
            {
                var nextFolio = Shrinkages.Count == 0 ? 1L : Shrinkages.Max(x => x.Folio) + 1L;
                s = Shrinkage.CreateDraft(nextFolio, request.Notes, drafts, utcNow, request.UserId, request.UserNameSnapshot).Value;
                Shrinkages.Add(s);
            }

            if (request.CompleteNow)
            {
                foreach (var item in s.Items)
                {
                    var p = _inventory.Products.First(x => x.Id == item.ProductId);
                    item.ApplyCompletionSnapshot(p.SalePrice, p.PurchasePrice);
                    p.AdjustStockBy(-item.Quantity, utcNow);
                }

                s.Complete(utcNow, request.UserId, request.UserNameSnapshot);
            }

            return Task.FromResult(Result.Success(new SavedShrinkageDto(
                s.Id,
                s.Folio,
                s.FolioDisplay,
                s.Status,
                s.Items.Count,
                s.TotalUnits,
                s.TotalCost,
                s.ItemsWithoutCostCount)));
        }

        public Task<Result<SavedShrinkageDto>> CompleteDraftAsync(
            Guid shrinkageId,
            DateTimeOffset utcNow,
            Guid? userId = null,
            string? userNameSnapshot = null,
            CancellationToken cancellationToken = default)
        {
            var s = Shrinkages.First(x => x.Id == shrinkageId);
            foreach (var item in s.Items)
            {
                var p = _inventory.Products.First(x => x.Id == item.ProductId);
                item.ApplyCompletionSnapshot(p.SalePrice, p.PurchasePrice);
                p.AdjustStockBy(-item.Quantity, utcNow);
            }

            s.Complete(utcNow, userId, userNameSnapshot);
            return Task.FromResult(Result.Success(new SavedShrinkageDto(
                s.Id,
                s.Folio,
                s.FolioDisplay,
                s.Status,
                s.Items.Count,
                s.TotalUnits,
                s.TotalCost,
                s.ItemsWithoutCostCount)));
        }

        public Task<Result> DeleteDraftAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
        {
            Shrinkages.RemoveAll(s => s.Id == shrinkageId);
            return Task.FromResult(Result.Success());
        }

        public Task<ShrinkageReportResultDto> GetShrinkageReportAsync(
            ShrinkageReportFilter filter,
            PageRequest pageRequest,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new ShrinkageReportResultDto(
                new ShrinkageReportSummaryDto(0, 0m, 0m, 0),
                [],
                new PagedResult<ShrinkageReportProductDto>([], 0, 1, pageRequest.NormalizedPageSize)));

        private ShrinkageCatalogProductDto ToCatalogDto(Product p)
            => new(p.Id, p.Name, p.Barcode, "pz", p.CurrentStock, p.SupplierId, GetSupplierName(p.SupplierId), null, p.SalePrice, p.PurchasePrice);

        private string? GetSupplierName(Guid? supplierId)
            => supplierId.HasValue ? _suppliers.Suppliers.FirstOrDefault(s => s.Id == supplierId.Value)?.Name : null;
    }
}
