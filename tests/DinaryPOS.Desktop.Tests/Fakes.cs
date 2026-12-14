using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.InventoryCounts;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DinaryPOS.Desktop.Tests;

internal sealed class FakeToastService : ObservableObject, IToastService
{
    public string? Message { get; private set; }

    public bool IsError { get; private set; }

    public bool IsVisible => !string.IsNullOrWhiteSpace(Message);

    public List<(string Message, bool IsError)> History { get; } = [];

    public void ShowSuccess(string message)
    {
        Message = message;
        IsError = false;
        History.Add((message, false));
    }

    public void ShowError(string message)
    {
        Message = message;
        IsError = true;
        History.Add((message, true));
    }

    public void Dismiss()
    {
        Message = null;
        IsError = false;
    }
}

internal sealed class FakeProductImageStorage : IProductImageStorage
{
    public List<string> SavedPaths { get; } = [];

    public List<string> DeletedPaths { get; } = [];

    public Task<string> SaveImageAsync(Guid productId, string sourceFilePath, CancellationToken cancellationToken = default)
    {
        var path = $"images/{productId:N}_{SavedPaths.Count + 1}.png";
        SavedPaths.Add(path);
        return Task.FromResult(path);
    }

    public string? ResolveAbsolutePath(string? relativePath)
        => string.IsNullOrWhiteSpace(relativePath) ? null : $"/fake/{relativePath}";

    public void DeleteImage(string? relativePath)
    {
        if (!string.IsNullOrWhiteSpace(relativePath))
        {
            DeletedPaths.Add(relativePath);
        }
    }
}

internal sealed class FakeSaleRepository : ISaleRepository
{
    private long _nextFolio = 1;

    public List<SalesGroupLookupDto> Groups { get; } = [];

    public List<(PosProductDto Product, IReadOnlySet<Guid> GroupIds)> Catalog { get; } = [];

    public List<CompleteSaleRequest> CompletedRequests { get; } = [];

    public Result<CompletedSaleDto>? ForcedCompleteSaleFailure { get; set; }

    public Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<(PosProductDto Product, IReadOnlySet<Guid> GroupIds)> query = Catalog;
        if (salesGroupId.HasValue)
        {
            query = query.Where(x => x.GroupIds.Contains(salesGroupId.Value));
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            query = query.Where(x =>
                x.Product.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                (x.Product.Barcode?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return Task.FromResult(new PosCatalogDto(Groups.ToList(), query.Select(x => x.Product).ToList()));
    }

    public Task<IReadOnlyList<PosProductDto>> SearchPosProductsAsync(
        string searchText,
        int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var matches = Catalog
            .Select(x => x.Product)
            .Where(p =>
                p.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                (p.Barcode?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false))
            .Take(limit)
            .ToList();

        return Task.FromResult<IReadOnlyList<PosProductDto>>(matches);
    }

    public Task<PosProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var product = Catalog.Select(x => x.Product).FirstOrDefault(p => p.Barcode == barcode);
        return Task.FromResult(product);
    }

    public Task<Result<CompletedSaleDto>> CompleteSaleAsync(
        CompleteSaleRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        CompletedRequests.Add(request);
        if (ForcedCompleteSaleFailure is not null)
        {
            return Task.FromResult(ForcedCompleteSaleFailure);
        }

        decimal total = 0m;
        foreach (var item in request.Items)
        {
            var prod = Catalog.FirstOrDefault(x => x.Product.Id == item.ProductId).Product;
            if (prod is null)
            {
                return Task.FromResult(Result.Failure<CompletedSaleDto>(
                    DomainError.NotFound("Sale.ProductNotFound", "Producto no encontrado.")));
            }

            var unitPrice = item.CustomUnitPrice ??
                (prod.WholesaleMinQuantity is > 0m && prod.WholesalePrice.HasValue && item.Quantity >= prod.WholesaleMinQuantity.Value
                    ? prod.WholesalePrice.Value
                    : prod.SalePrice);

            var line = SalePricingCalculator.CalculateLine(item.Quantity, unitPrice, item.DiscountPercent, prod.TaxRate);
            total += line.LineTotal;
        }

        total = SalePricingCalculator.RoundCurrency(total);
        var cash = request.IsQuickPayExact ? total : request.CashAmount;
        var tendered = cash + request.CardAmount + request.TransferAmount;
        if (tendered < total)
        {
            return Task.FromResult(Result.Failure<CompletedSaleDto>(
                DomainError.Validation("Sale.InsufficientPayment", "Pago insuficiente.")));
        }

        var folio = _nextFolio++;
        var method = request.CardAmount > 0m && cash == 0m && request.TransferAmount == 0m
            ? PaymentMethod.Card
            : (request.CardAmount > 0m || request.TransferAmount > 0m) && cash > 0m
                ? PaymentMethod.Mixed
                : PaymentMethod.Cash;

        return Task.FromResult(Result.Success(new CompletedSaleDto(
            SaleId: Guid.CreateVersion7(),
            Folio: folio,
            FolioDisplay: $"#{folio:D6}",
            Total: total,
            ChangeAmount: SalePricingCalculator.RoundCurrency(tendered - total),
            PaymentMethod: method)));
    }

    public Task<SalesReportResultDto> GetSalesReportAsync(SalesReportFilter filter, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<SaleDetailDto?> GetSaleDetailAsync(Guid saleId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<Result> CancelSaleAsync(Guid saleId, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<Result<bool>> ReturnSaleItemAsync(Guid saleId, Guid saleItemId, decimal? quantityToReturn, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}

internal sealed class FakeCustomerRepository : ICustomerRepository
{
    public List<Customer> Customers { get; } = [];

    public Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<Customer> query = Customers.Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            query = query.Where(c => c.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }

        IReadOnlyList<CustomerLookupDto> list = query
            .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Customers.FirstOrDefault(c => c.Id == id));

    public Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default)
        => Task.FromResult(Customers.Any(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task AddAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        Customers.Add(customer);
        return Task.CompletedTask;
    }
}

internal sealed class FakeInventoryRepository : IInventoryRepository
{
    public static readonly Guid DefaultUnitId = new("01900000-0000-7000-8000-000000000001");

    public List<Product> Products { get; } = [];

    public InventoryLookupsDto Lookups { get; set; } = new([], [], [], []);

    public BulkUpdateProductsRequest? LastBulkRequest { get; private set; }

    public bool ThrowOnUpdate { get; set; }

    public Task<IReadOnlyList<Product>> GetProductsAsync(ProductFilter filter, CancellationToken cancellationToken = default)
    {
        var query = FilterProducts(filter);
        return Task.FromResult<IReadOnlyList<Product>>(SortProducts(query, filter.SortBy, filter.SortDirection).ToList());
    }

    public Task<(PagedResult<Product> Page, int LowStockCount)> GetProductsPageAsync(
        ProductFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        var matched = SortProducts(FilterProducts(filter), filter.SortBy, filter.SortDirection).ToList();
        var total = matched.Count;
        var lowStock = matched.Count(p => p.IsLowStock);
        var size = pageRequest.NormalizedPageSize;
        var totalPages = size is > 0 ? Math.Max(1, (int)Math.Ceiling(total / (double)size.Value)) : 1;
        var pageNum = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

        var items = size is > 0
            ? matched.Skip((pageNum - 1) * size.Value).Take(size.Value).ToList()
            : matched;

        return Task.FromResult((new PagedResult<Product>(items, total, pageNum, size), lowStock));
    }

    private IEnumerable<Product> FilterProducts(ProductFilter filter)
    {
        IEnumerable<Product> query = Products;
        query = filter.Status switch
        {
            ProductStatusFilter.ActiveOnly => query.Where(p => p.IsActive),
            ProductStatusFilter.InactiveOnly => query.Where(p => !p.IsActive),
            ProductStatusFilter.LowStockOnly => query.Where(p => p.IsLowStock),
            _ => query,
        };

        if (filter.SupplierId.HasValue)
        {
            query = query.Where(p => p.SupplierId == filter.SupplierId.Value);
        }

        if (filter.CategoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            query = query.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return query;
    }

    private static IOrderedEnumerable<Product> SortProducts(
        IEnumerable<Product> items,
        ProductSortColumn sortBy,
        SortDirection direction)
    {
        var asc = direction == SortDirection.Ascending;
        return (sortBy, asc) switch
        {
            (ProductSortColumn.Barcode, true) => items.OrderBy(p => p.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.Barcode, false) => items.OrderByDescending(p => p.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, true) => items.OrderBy(p => p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, false) => items.OrderByDescending(p => p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, true) => items.OrderBy(p => p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, false) => items.OrderByDescending(p => p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.Name, false) => items.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            _ => items.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
        };
    }

    public Task<Product?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Products.FirstOrDefault(p => p.Id == id));

    public Task<bool> ActiveBarcodeExistsAsync(string barcode, Guid? excludeProductId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Products.Any(p => p.IsActive && p.Barcode == barcode && p.Id != excludeProductId));

    public Task AddProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        Products.Add(product);
        return Task.CompletedTask;
    }

    public Task UpdateProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        if (ThrowOnUpdate)
        {
            throw new InvalidOperationException("Simulated DB write failure");
        }

        return Task.CompletedTask;
    }

    public Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Lookups);

    public Task<Guid> GetDefaultUnitIdAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(DefaultUnitId);

    public Task<bool> CategoryNameExistsAsync(string name, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task AddCategoryAsync(Category category, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<bool> SalesGroupNameExistsAsync(string name, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task<int> GetNextSalesGroupDisplayOrderAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(1);

    public Task AddSalesGroupAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<Result<BulkUpdateProductsResult>> BulkUpdateProductsAsync(
        BulkUpdateProductsRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        LastBulkRequest = request;

        IEnumerable<Product> targeted = request.Selection.ApplyToFilter
            ? FilterProducts(request.Selection.Filter ?? new ProductFilter())
            : Products.Where(p => request.Selection.SelectedIds.Contains(p.Id));

        if (request.Selection.ExcludedIds is { Count: > 0 } excluded)
        {
            var excludedSet = excluded.ToHashSet();
            targeted = targeted.Where(p => !excludedSet.Contains(p.Id));
        }

        var list = targeted.ToList();
        foreach (var prod in list)
        {
            if (request.Action == BulkProductActionType.SoftDelete)
            {
                prod.Deactivate(utcNow);
            }
            else if (request.Action is BulkProductActionType.AssignSupplier or BulkProductActionType.ChangeUnitOfMeasure or BulkProductActionType.AssignCategory)
            {
                var supplierId = request.Action == BulkProductActionType.AssignSupplier ? request.TargetId : prod.SupplierId;
                var unitId = request.Action == BulkProductActionType.ChangeUnitOfMeasure ? request.TargetId!.Value : prod.UnitOfMeasureId;
                var categoryId = request.Action == BulkProductActionType.AssignCategory ? request.TargetId : prod.CategoryId;
                prod.Update(new ProductData(
                    prod.Name,
                    prod.Description,
                    prod.LocationReference,
                    prod.Barcode,
                    prod.CurrentStock,
                    prod.MinStock,
                    prod.MaxStock,
                    unitId,
                    categoryId,
                    supplierId,
                    prod.PurchasePrice,
                    prod.SalePrice,
                    prod.WholesaleMinQuantity,
                    prod.WholesalePrice,
                    prod.TaxRate,
                    prod.ImagePath), utcNow);
            }
        }

        return Task.FromResult(Result.Success(new BulkUpdateProductsResult(list.Count)));
    }
}

internal sealed class FakeSalesGroupRepository : ISalesGroupRepository
{
    public List<SalesGroup> Groups { get; } = [];

    public List<Guid> DeletedIds { get; } = [];

    public Task<IReadOnlyList<SalesGroupListItemDto>> GetListAsync(SalesGroupFilter filter, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<SalesGroupListItemDto> result = Groups
            .Select(g => new SalesGroupListItemDto(g.Id, g.Name, g.ColorHex, g.DisplayOrder, g.IsSystem, 0))
            .ToList();
        return Task.FromResult(result);
    }

    public Task<SalesGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Groups.FirstOrDefault(g => g.Id == id));

    public Task<bool> NameExistsAsync(string name, Guid? excludeSalesGroupId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Groups.Any(g => string.Equals(g.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) && g.Id != excludeSalesGroupId));

    public Task AddAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
    {
        Groups.Add(salesGroup);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DeletedIds.Add(id);
        Groups.RemoveAll(g => g.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class FakeSupplierRepository : ISupplierRepository
{
    public List<SupplierListItemDto> Suppliers { get; } = [];

    public Task<IReadOnlyList<SupplierListItemDto>> GetListAsync(SupplierFilter filter, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<SupplierListItemDto>>(Suppliers.ToList());

    public Task<Supplier?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult<Supplier?>(null);

    public Task<bool> NameExistsAsync(string name, Guid? excludeSupplierId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task AddAsync(Supplier supplier, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task UpdateAsync(Supplier supplier, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

internal sealed class FakePurchaseRepository : IPurchaseRepository
{
    private readonly FakeInventoryRepository? _inventoryRepo;
    private long _nextFolio = 1;

    public FakePurchaseRepository(FakeInventoryRepository? inventoryRepo = null)
    {
        _inventoryRepo = inventoryRepo;
    }

    public List<PurchaseDetailDto> Stored { get; } = [];

    public SavePurchaseRequest? LastSaveRequest { get; private set; }

    public Task<PagedResult<PurchaseCatalogProductDto>> GetCatalogPageAsync(
        PurchaseCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        var products = (_inventoryRepo?.Products ?? [])
            .Where(p => p.IsActive);

        if (filter.SupplierId.HasValue)
        {
            products = products.Where(p => p.SupplierId == filter.SupplierId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            products = products.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (p.Category?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (p.Supplier?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        var ordered = products
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id)
            .Select(ToCatalogDto)
            .ToList();

        var pageSize = pageRequest.NormalizedPageSize;
        var totalPages = pageSize is > 0 && ordered.Count > 0
            ? (int)Math.Ceiling(ordered.Count / (double)pageSize.Value)
            : 1;
        var pageNumber = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

        var items = pageSize is > 0
            ? ordered.Skip((pageNumber - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : ordered;

        return Task.FromResult(new PagedResult<PurchaseCatalogProductDto>(items, ordered.Count, pageNumber, pageSize));
    }

    public Task<PurchaseCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var match = (_inventoryRepo?.Products ?? [])
            .FirstOrDefault(p =>
                p.IsActive &&
                !string.IsNullOrWhiteSpace(p.Barcode) &&
                string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(match is null ? null : ToCatalogDto(match));
    }

    public Task<IReadOnlyDictionary<Guid, PurchaseCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        var idSet = productIds.ToHashSet();
        IReadOnlyDictionary<Guid, PurchaseCatalogProductDto> result = (_inventoryRepo?.Products ?? [])
            .Where(p => p.IsActive && idSet.Contains(p.Id))
            .ToDictionary(p => p.Id, ToCatalogDto);

        return Task.FromResult(result);
    }

    private static PurchaseCatalogProductDto ToCatalogDto(Product p) => new(
        Id: p.Id,
        Name: p.Name,
        Barcode: p.Barcode,
        UnitSymbol: p.UnitOfMeasure?.Symbol ?? "pz",
        CurrentStock: p.CurrentStock,
        MinStock: p.MinStock,
        SupplierId: p.SupplierId,
        SupplierName: p.Supplier?.Name,
        CategoryName: p.Category?.Name,
        PurchasePrice: p.PurchasePrice,
        SalePrice: p.SalePrice);

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PurchaseSummaryDto> list = Stored
            .Where(p => p.Status == status)
            .Select(p => new PurchaseSummaryDto(
                p.Id,
                p.Folio,
                p.FolioDisplay,
                p.Status,
                p.CreatedAtUtc,
                p.UpdatedAtUtc,
                p.CompletedAtUtc,
                p.SupplierId,
                p.SupplierName,
                p.Notes,
                p.AveragePurchasePrice,
                p.Items.Count,
                p.Items.Sum(i => i.TotalReceivedQuantity),
                p.Total))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<PurchaseDetailDto?> GetPurchaseDetailAsync(Guid purchaseId, CancellationToken cancellationToken = default)
        => Task.FromResult(Stored.FirstOrDefault(p => p.Id == purchaseId));

    public Task<Result<SavedPurchaseDto>> SavePurchaseAsync(
        SavePurchaseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        LastSaveRequest = request;
        var folio = _nextFolio++;
        var folioDisplay = $"#C{folio:D5}";
        var status = request.CompleteNow ? PurchaseStatus.Completed : PurchaseStatus.Draft;
        var items = request.Items.Select(i =>
        {
            var catalogProduct = _inventoryRepo?.Products.FirstOrDefault(p => p.Id == i.ProductId);
            var amounts = PurchasePricingCalculator.CalculateLine(
                i.Quantity, i.BonusQuantity, i.UnitCost, i.ProrateBonusIntoCost, i.SalePrice);
            return new PurchaseDetailItemDto(
                Guid.CreateVersion7(),
                i.ProductId,
                catalogProduct?.Name ?? "Producto",
                catalogProduct?.Barcode,
                catalogProduct?.UnitOfMeasure?.Symbol ?? "pz",
                amounts.NormalizedQuantity,
                amounts.NormalizedBonusQuantity,
                amounts.TotalReceivedQuantity,
                i.ProrateBonusIntoCost,
                amounts.NormalizedUnitCost,
                amounts.EffectiveUnitCost,
                amounts.NormalizedSalePrice,
                amounts.Subtotal,
                null,
                null,
                amounts.EffectiveUnitCost,
                catalogProduct?.IsActive ?? true);
        }).ToList();

        var total = PurchasePricingCalculator.RoundCurrency(items.Sum(i => i.Subtotal));
        var id = request.PurchaseId ?? Guid.CreateVersion7();
        Stored.RemoveAll(p => p.Id == id);
        Stored.Add(new PurchaseDetailDto(
            id,
            folio,
            folioDisplay,
            status,
            utcNow,
            utcNow,
            request.CompleteNow ? utcNow : null,
            request.SupplierId,
            null,
            request.Notes,
            request.AveragePurchasePrice,
            total,
            items));

        return Task.FromResult(Result.Success(new SavedPurchaseDto(id, folio, folioDisplay, status, total)));
    }

    public Task<Result> DeleteDraftAsync(Guid purchaseId, CancellationToken cancellationToken = default)
    {
        Stored.RemoveAll(p => p.Id == purchaseId && p.Status == PurchaseStatus.Draft);
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FakeInventoryCountRepository : IInventoryCountRepository
{
    private readonly FakeInventoryRepository? _inventoryRepo;
    private long _nextFolio = 1;

    public FakeInventoryCountRepository(FakeInventoryRepository? inventoryRepo = null)
    {
        _inventoryRepo = inventoryRepo;
    }

    public List<InventoryCountDetailDto> Stored { get; } = [];

    public SaveInventoryCountRequest? LastSaveRequest { get; private set; }

    public Task<PagedResult<InventoryCountCatalogProductDto>> GetCatalogPageAsync(
        InventoryCountCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        var products = (_inventoryRepo?.Products ?? [])
            .Where(p => p.IsActive);

        if (filter.WithoutSupplierOnly)
        {
            products = products.Where(p => !p.SupplierId.HasValue);
        }
        else if (filter.SupplierId.HasValue)
        {
            products = products.Where(p => p.SupplierId == filter.SupplierId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            products = products.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (p.Category?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (p.Supplier?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        var ordered = products
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id)
            .Select(ToCatalogDto)
            .ToList();

        var pageSize = pageRequest.NormalizedPageSize;
        var totalPages = pageSize is > 0 && ordered.Count > 0
            ? (int)Math.Ceiling(ordered.Count / (double)pageSize.Value)
            : 1;
        var pageNumber = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

        var items = pageSize is > 0
            ? ordered.Skip((pageNumber - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : ordered;

        return Task.FromResult(new PagedResult<InventoryCountCatalogProductDto>(items, ordered.Count, pageNumber, pageSize));
    }

    public Task<InventoryCountCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var match = (_inventoryRepo?.Products ?? [])
            .FirstOrDefault(p =>
                p.IsActive &&
                !string.IsNullOrWhiteSpace(p.Barcode) &&
                string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(match is null ? null : ToCatalogDto(match));
    }

    public Task<IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        var idSet = productIds.ToHashSet();
        IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto> result = (_inventoryRepo?.Products ?? [])
            .Where(p => p.IsActive && idSet.Contains(p.Id))
            .ToDictionary(p => p.Id, ToCatalogDto);

        return Task.FromResult(result);
    }

    private static InventoryCountCatalogProductDto ToCatalogDto(Product p) => new(
        Id: p.Id,
        Name: p.Name,
        Barcode: p.Barcode,
        UnitSymbol: p.UnitOfMeasure?.Symbol ?? "pz",
        CurrentStock: p.CurrentStock,
        SupplierId: p.SupplierId,
        SupplierName: p.Supplier?.Name,
        CategoryName: p.Category?.Name,
        PurchasePrice: p.PurchasePrice);

    public Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<InventoryCountSummaryDto> list = Stored
            .Where(c => c.Status == status)
            .Select(c => new InventoryCountSummaryDto(
                c.Id,
                c.Folio,
                c.FolioDisplay,
                c.Status,
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                c.CompletedAtUtc,
                c.Notes,
                c.Items.Count,
                c.Items.Count(i => i.Difference != 0m),
                c.TotalOverageUnits,
                c.TotalShortageUnits,
                c.NetUnitDifference,
                c.TotalCostDifference,
                c.UserName))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<InventoryCountDetailDto?> GetInventoryCountDetailAsync(Guid inventoryCountId, CancellationToken cancellationToken = default)
        => Task.FromResult(Stored.FirstOrDefault(c => c.Id == inventoryCountId));

    public Task<Result<SavedInventoryCountDto>> SaveInventoryCountAsync(
        SaveInventoryCountRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        LastSaveRequest = request;
        var existing = request.InventoryCountId.HasValue
            ? Stored.FirstOrDefault(c => c.Id == request.InventoryCountId.Value)
            : null;
        var folio = existing?.Folio ?? _nextFolio++;
        var folioDisplay = $"#I{folio:D5}";
        var status = request.CompleteNow ? InventoryCountStatus.Completed : InventoryCountStatus.Draft;

        var items = request.Items.Select(i =>
        {
            var prod = _inventoryRepo?.Products.FirstOrDefault(p => p.Id == i.ProductId);
            var prev = prod?.CurrentStock ?? 0m;
            var diff = Math.Round(i.CountedQuantity - prev, 4, MidpointRounding.AwayFromZero);
            var cost = prod?.PurchasePrice;
            var costDiff = cost.HasValue ? Math.Round(diff * cost.Value, 2, MidpointRounding.AwayFromZero) : 0m;
            if (request.CompleteNow && prod is not null)
            {
                prod.SetStock(i.CountedQuantity, utcNow);
            }

            return new InventoryCountDetailItemDto(
                Guid.CreateVersion7(),
                i.ProductId,
                prod?.Name ?? "Producto",
                prod?.Barcode,
                null,
                "pz",
                prev,
                i.CountedQuantity,
                diff,
                cost,
                costDiff,
                prod?.IsActive ?? true);
        }).ToList();

        var overage = Math.Round(items.Where(i => i.Difference > 0m).Sum(i => i.Difference), 4, MidpointRounding.AwayFromZero);
        var shortage = Math.Round(items.Where(i => i.Difference < 0m).Sum(i => Math.Abs(i.Difference)), 4, MidpointRounding.AwayFromZero);
        var net = Math.Round(overage - shortage, 4, MidpointRounding.AwayFromZero);
        var totalCostDiff = Math.Round(items.Sum(i => i.CostDifference), 2, MidpointRounding.AwayFromZero);

        var id = existing?.Id ?? Guid.CreateVersion7();
        Stored.RemoveAll(c => c.Id == id);
        Stored.Add(new InventoryCountDetailDto(
            id,
            folio,
            folioDisplay,
            status,
            existing?.CreatedAtUtc ?? utcNow,
            utcNow,
            request.CompleteNow ? utcNow : null,
            request.Notes,
            overage,
            shortage,
            net,
            totalCostDiff,
            items,
            request.UserNameSnapshot));

        return Task.FromResult(Result.Success(new SavedInventoryCountDto(
            id, folio, folioDisplay, status, items.Count, net, totalCostDiff)));
    }

    public Task<Result<SavedInventoryCountDto>> CompleteDraftAsync(
        Guid inventoryCountId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        var draft = Stored.FirstOrDefault(c => c.Id == inventoryCountId);
        if (draft is null)
        {
            return Task.FromResult(Result.Failure<SavedInventoryCountDto>(
                DomainError.NotFound("InventoryCount.NotFound", "No se encontró el borrador de inventario.")));
        }

        if (draft.Status != InventoryCountStatus.Draft)
        {
            return Task.FromResult(Result.Failure<SavedInventoryCountDto>(
                DomainError.Conflict("InventoryCount.AlreadyCompleted", "Este inventario ya fue concluido.")));
        }

        var items = new List<InventoryCountDetailItemDto>(draft.Items.Count);
        foreach (var item in draft.Items)
        {
            var prod = _inventoryRepo?.Products.FirstOrDefault(p => p.Id == item.ProductId);
            if (prod is not null && !prod.IsActive)
            {
                return Task.FromResult(Result.Failure<SavedInventoryCountDto>(
                    DomainError.Validation("InventoryCount.InactiveProduct", "Producto eliminado.")));
            }

            var prev = prod?.CurrentStock ?? item.PreviousStockSnapshot;
            var diff = Math.Round(item.CountedQuantity - prev, 4, MidpointRounding.AwayFromZero);
            var cost = prod?.PurchasePrice ?? item.UnitCostSnapshot;
            var costDiff = cost.HasValue ? Math.Round(diff * cost.Value, 2, MidpointRounding.AwayFromZero) : 0m;
            prod?.SetStock(item.CountedQuantity, utcNow);

            items.Add(item with
            {
                PreviousStockSnapshot = prev,
                Difference = diff,
                UnitCostSnapshot = cost,
                CostDifference = costDiff,
                IsProductActive = true,
            });
        }

        var overage = Math.Round(items.Where(i => i.Difference > 0m).Sum(i => i.Difference), 4, MidpointRounding.AwayFromZero);
        var shortage = Math.Round(items.Where(i => i.Difference < 0m).Sum(i => Math.Abs(i.Difference)), 4, MidpointRounding.AwayFromZero);
        var net = Math.Round(overage - shortage, 4, MidpointRounding.AwayFromZero);
        var totalCostDiff = Math.Round(items.Sum(i => i.CostDifference), 2, MidpointRounding.AwayFromZero);

        Stored.RemoveAll(c => c.Id == draft.Id);
        Stored.Add(draft with
        {
            Status = InventoryCountStatus.Completed,
            UpdatedAtUtc = utcNow,
            CompletedAtUtc = utcNow,
            TotalOverageUnits = overage,
            TotalShortageUnits = shortage,
            NetUnitDifference = net,
            TotalCostDifference = totalCostDiff,
            Items = items,
            UserName = userNameSnapshot ?? draft.UserName,
        });

        return Task.FromResult(Result.Success(new SavedInventoryCountDto(
            draft.Id, draft.Folio, draft.FolioDisplay, InventoryCountStatus.Completed, items.Count, net, totalCostDiff)));
    }

    public Task<Result> DeleteDraftAsync(Guid inventoryCountId, CancellationToken cancellationToken = default)
    {
        Stored.RemoveAll(c => c.Id == inventoryCountId && c.Status == InventoryCountStatus.Draft);
        return Task.FromResult(Result.Success());
    }
}
