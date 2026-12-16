using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;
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

    public List<(string? SearchText, Guid? SalesGroupId, bool DefaultToFirstGroup)> CatalogCalls { get; } = [];

    public Result<CompletedSaleDto>? ForcedCompleteSaleFailure { get; set; }

    public Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        bool defaultToFirstGroup = false,
        CancellationToken cancellationToken = default)
    {
        CatalogCalls.Add((searchText, salesGroupId, defaultToFirstGroup));

        Guid? effectiveGroupId = salesGroupId.HasValue && Groups.Any(g => g.Id == salesGroupId.Value)
            ? salesGroupId
            : defaultToFirstGroup
                ? (Groups.Count > 0 ? Groups[0].Id : null)
                : salesGroupId;

        if (defaultToFirstGroup && effectiveGroupId is null)
        {
            return Task.FromResult(new PosCatalogDto(Groups.ToList(), [], null));
        }

        IEnumerable<(PosProductDto Product, IReadOnlySet<Guid> GroupIds)> query = Catalog;
        if (effectiveGroupId.HasValue)
        {
            query = query.Where(x => x.GroupIds.Contains(effectiveGroupId.Value));
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            query = query.Where(x =>
                x.Product.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                (x.Product.Barcode?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return Task.FromResult(new PosCatalogDto(Groups.ToList(), query.Select(x => x.Product).ToList(), effectiveGroupId));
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
        var product = Catalog
            .Select(x => x.Product)
            .FirstOrDefault(p => string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase));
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
}

internal sealed class FakeSalesReportRepository : ISalesReportRepository
{
    public List<SaleDetailDto> Sales { get; } = [];

    public List<Guid> CancelledIds { get; } = [];

    public List<(Guid SaleId, Guid SaleItemId, decimal? Quantity)> ReturnedItems { get; } = [];

    public Task<SalesReportResultDto> GetSalesReportAsync(
        SalesReportFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<SaleDetailDto> query = Sales;

        if (filter.FromUtc.HasValue)
        {
            var from = filter.FromUtc.Value.ToUniversalTime();
            query = query.Where(s => s.SoldAtUtc.ToUniversalTime() >= from);
        }

        if (filter.ToUtc.HasValue)
        {
            var to = filter.ToUtc.Value.ToUniversalTime();
            query = query.Where(s => s.SoldAtUtc.ToUniversalTime() <= to);
        }

        if (filter.UserId.HasValue)
        {
            query = query.Where(s => string.Equals(s.UserName, filter.UserId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            query = query.Where(s =>
                s.FolioDisplay.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.CustomerName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (s.UserName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (s.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        var desc = pageRequest?.SortDirection == SortDirection.Descending;
        var sortBy = pageRequest?.SortBy?.Trim().ToLowerInvariant();
        IOrderedEnumerable<SaleDetailDto> ordered = sortBy switch
        {
            "folio" => desc ? query.OrderByDescending(s => s.Folio) : query.OrderBy(s => s.Folio),
            "customer" => desc
                ? query.OrderByDescending(s => s.CustomerName ?? "Público en general", StringComparer.CurrentCultureIgnoreCase).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.CustomerName ?? "Público en general", StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Folio),
            "user" => desc
                ? query.OrderByDescending(s => s.UserName ?? "—", StringComparer.CurrentCultureIgnoreCase).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.UserName ?? "—", StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Folio),
            "subtotal" => desc ? query.OrderByDescending(s => s.Subtotal).ThenByDescending(s => s.Folio) : query.OrderBy(s => s.Subtotal).ThenBy(s => s.Folio),
            "tax" => desc ? query.OrderByDescending(s => s.TaxTotal).ThenByDescending(s => s.Folio) : query.OrderBy(s => s.TaxTotal).ThenBy(s => s.Folio),
            "discount" => desc ? query.OrderByDescending(s => s.DiscountTotal).ThenByDescending(s => s.Folio) : query.OrderBy(s => s.DiscountTotal).ThenBy(s => s.Folio),
            "total" => desc ? query.OrderByDescending(s => s.Total).ThenByDescending(s => s.Folio) : query.OrderBy(s => s.Total).ThenBy(s => s.Folio),
            _ => desc ? query.OrderByDescending(s => s.SoldAtUtc).ThenByDescending(s => s.Folio) : query.OrderBy(s => s.SoldAtUtc).ThenBy(s => s.Folio),
        };

        var allRows = ordered.Select(s => new SaleReportRowDto(
            s.Id,
            s.Folio,
            s.FolioDisplay,
            s.SoldAtUtc,
            s.CustomerName,
            s.PaymentMethod,
            s.Status,
            s.Subtotal,
            s.TaxTotal,
            s.DiscountTotal,
            s.Total,
            s.RefundedAmount,
            s.TotalProfit,
            s.Items.Count,
            s.Items.Count(i => !i.IsReturned && !i.Profit.HasValue),
            s.Notes,
            s.UserName)).ToList();

        var active = allRows.Where(r => r.Status == SaleStatus.Completed).ToList();
        var summary = new SalesReportSummaryDto(
            ActiveTicketsCount: active.Count,
            CancelledTicketsCount: allRows.Count - active.Count,
            SubtotalTotal: active.Sum(r => r.Subtotal),
            TaxTotal: active.Sum(r => r.TaxTotal),
            DiscountTotal: active.Sum(r => r.DiscountTotal),
            TotalSold: active.Sum(r => r.Total),
            TotalProfit: active.Where(r => r.TotalProfit.HasValue).Sum(r => r.TotalProfit!.Value),
            ItemsWithoutCostCount: active.Sum(r => r.ItemsWithoutCostCount));

        var pageSize = pageRequest?.NormalizedPageSize;
        var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;
        var totalPages = pageSize is > 0 && allRows.Count > 0
            ? (int)Math.Ceiling(allRows.Count / (double)pageSize.Value)
            : 1;
        var clampedPage = Math.Clamp(requestedPage, 1, totalPages);
        var pagedRows = pageSize is > 0
            ? allRows.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : allRows;

        return Task.FromResult(new SalesReportResultDto(pagedRows, summary, allRows.Count, clampedPage, pageSize));
    }

    public Task<SaleDetailDto?> GetSaleDetailAsync(Guid saleId, CancellationToken cancellationToken = default)
        => Task.FromResult(Sales.FirstOrDefault(s => s.Id == saleId));

    public Task<Result> CancelSaleAsync(
        Guid saleId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        CancelledIds.Add(saleId);
        var idx = Sales.FindIndex(s => s.Id == saleId);
        if (idx >= 0)
        {
            Sales[idx] = Sales[idx] with { Status = SaleStatus.Cancelled };
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result<bool>> ReturnSaleItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        ReturnedItems.Add((saleId, saleItemId, quantityToReturn));
        return Task.FromResult(Result.Success(false));
    }
}

internal sealed class FakeCustomerRepository : ICustomerRepository
{
    public List<Customer> Customers { get; } = [];

    public Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return Task.FromResult<IReadOnlyList<CustomerLookupDto>>([]);
        }

        IEnumerable<Customer> query = Customers
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            query = query.Where(c => c.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }

        IReadOnlyList<CustomerLookupDto> list = query
            .Take(limit)
            .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
            .ToList();
        return Task.FromResult(list);
    }

    public Dictionary<Guid, int> SalesCountByCustomerId { get; } = [];

    public Task<IReadOnlyList<CustomerListItemDto>> GetListAsync(
        CustomerFilter filter,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<Customer> query = Customers
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            query = query.Where(c =>
                c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (c.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (c.Email?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (c.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        IReadOnlyList<CustomerListItemDto> list = query
            .Select(c => new CustomerListItemDto(
                c.Id,
                c.Name,
                c.Phone,
                c.Email,
                c.Notes,
                SalesCountByCustomerId.GetValueOrDefault(c.Id)))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Customers.FirstOrDefault(c => c.Id == id));

    public Task<bool> NameExistsAsync(
        string name,
        Guid? excludeCustomerId = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Customers.Any(c =>
            c.IsActive &&
            (!excludeCustomerId.HasValue || c.Id != excludeCustomerId.Value) &&
            string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task AddAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        Customers.Add(customer);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var idx = Customers.FindIndex(c => c.Id == customer.Id);
        if (idx >= 0)
        {
            Customers[idx] = customer;
        }

        return Task.CompletedTask;
    }

    public Task SoftDeleteAsync(Guid id, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
    {
        var existing = Customers.FirstOrDefault(c => c.Id == id && c.IsActive);
        existing?.Deactivate(utcNow);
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

    public Task<IReadOnlyList<Product>> GetProductsAsync(
        ProductFilter filter,
        bool includeSalesGroups = true,
        CancellationToken cancellationToken = default)
    {
        var query = FilterProducts(filter);
        return Task.FromResult<IReadOnlyList<Product>>(SortProducts(query, filter.SortBy, filter.SortDirection).ToList());
    }

    public Task<int> CountProductsAsync(ProductFilter filter, CancellationToken cancellationToken = default)
        => Task.FromResult(FilterProducts(filter).Count());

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
        => Task.FromResult(Products.Any(p =>
            p.IsActive &&
            string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase) &&
            p.Id != excludeProductId));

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

    public Task<int> GetNextDisplayOrderAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Groups.Count == 0 ? 0 : Groups.Max(g => g.DisplayOrder) + 1);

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

internal sealed class FakeCategoryRepository : ICategoryRepository
{
    public List<Category> Categories { get; } = [];

    public Task<IReadOnlyList<CategoryListItemDto>> GetListAsync(CategoryFilter filter, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<CategoryListItemDto>>(
            Categories.Select(c => new CategoryListItemDto(c.Id, c.Name, c.Description, 0)).ToList());

    public Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Categories.FirstOrDefault(c => c.Id == id));

    public Task<bool> NameExistsAsync(string name, Guid? excludeCategoryId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Categories.Any(c =>
            string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) &&
            c.Id != excludeCategoryId));

    public Task AddAsync(Category category, CancellationToken cancellationToken = default)
    {
        Categories.Add(category);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Category category, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Categories.RemoveAll(c => c.Id == id);
        return Task.CompletedTask;
    }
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

    public async Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => (await GetPurchasesPageAsync(status, new PageRequest(1, null), searchText, cancellationToken)).Items;

    public Task<PagedResult<PurchaseSummaryDto>> GetPurchasesPageAsync(
        PurchaseStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<PurchaseDetailDto> query = Stored
            .Where(p => p.Status == status)
            .OrderByDescending(p => p.CompletedAtUtc ?? p.UpdatedAtUtc)
            .ThenByDescending(p => p.Folio);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim();
            query = query.Where(p =>
                p.FolioDisplay.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (p.SupplierName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (p.UserName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (p.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        var ordered = query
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
                p.Total,
                p.UserName))
            .ToList();

        var pageSize = pageRequest.NormalizedPageSize;
        var totalPages = pageSize is > 0 && ordered.Count > 0
            ? (int)Math.Ceiling(ordered.Count / (double)pageSize.Value)
            : 1;
        var pageNumber = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

        var items = pageSize is > 0
            ? ordered.Skip((pageNumber - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : ordered;

        return Task.FromResult(new PagedResult<PurchaseSummaryDto>(items, ordered.Count, pageNumber, pageSize));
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

    public async Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => (await GetInventoryCountsPageAsync(status, new PageRequest(1, null), searchText, cancellationToken)).Items;

    public Task<PagedResult<InventoryCountSummaryDto>> GetInventoryCountsPageAsync(
        InventoryCountStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<InventoryCountDetailDto> query = Stored
            .Where(c => c.Status == status)
            .OrderByDescending(c => c.CompletedAtUtc ?? c.UpdatedAtUtc)
            .ThenByDescending(c => c.Folio);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim();
            query = query.Where(c =>
                c.FolioDisplay.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (c.UserName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                (c.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        var ordered = query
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

        var pageSize = pageRequest.NormalizedPageSize;
        var totalPages = pageSize is > 0 && ordered.Count > 0
            ? (int)Math.Ceiling(ordered.Count / (double)pageSize.Value)
            : 1;
        var pageNumber = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

        var items = pageSize is > 0
            ? ordered.Skip((pageNumber - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : ordered;

        return Task.FromResult(new PagedResult<InventoryCountSummaryDto>(items, ordered.Count, pageNumber, pageSize));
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

internal sealed class FakeCashRegisterRepository : ICashRegisterRepository
{
    private long _nextFolio = 1;

    public List<CashRegisterShift> Shifts { get; } = [];

    public List<CashRegisterMovement> Movements { get; } = [];

    public List<(Guid ShiftId, decimal Cash, decimal Card, decimal Transfer)> ShiftSales { get; } = [];

    public List<(Guid ShiftId, CashRegisterSettledSaleDto Sale)> SettledSales { get; } = [];

    public List<UnpaidPurchaseOptionDto> UnpaidPurchases { get; } = [];

    public ActiveCashRegisterDto SeedOpenShift(decimal openingFund = 500m, Guid? userId = null, string? userName = "Cajero")
    {
        var shift = CashRegisterShift.Open(_nextFolio++, openingFund, DateTimeOffset.UtcNow, userId, userName).Value;
        Shifts.Add(shift);
        return BuildActiveDto(shift);
    }

    public Task<ActiveCashRegisterDto?> GetActiveShiftForUserAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        var shift = Shifts.FirstOrDefault(s => s.Status == CashRegisterShiftStatus.Open && s.UserId == userId);
        return Task.FromResult(shift is null ? null : BuildActiveDto(shift));
    }

    public Task<Result<ActiveCashRegisterDto>> OpenShiftAsync(
        decimal openingFund,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default)
    {
        if (Shifts.Any(s => s.Status == CashRegisterShiftStatus.Open && s.UserId == userId))
        {
            return Task.FromResult(Result.Failure<ActiveCashRegisterDto>(
                DomainError.Conflict("CashRegister.AlreadyOpen", "El usuario ya tiene una caja abierta.")));
        }

        var res = CashRegisterShift.Open(_nextFolio++, openingFund, utcNow, userId, userNameSnapshot);
        if (res.IsFailure)
        {
            return Task.FromResult(Result.Failure<ActiveCashRegisterDto>(res.Error));
        }

        Shifts.Add(res.Value);
        return Task.FromResult(Result.Success(BuildActiveDto(res.Value)));
    }

    public Task<Result<CashRegisterMovementDto>> DepositCashAsync(
        Guid shiftId,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default)
    {
        var shift = Shifts.FirstOrDefault(s => s.Id == shiftId);
        if (shift is null || shift.Status != CashRegisterShiftStatus.Open)
        {
            return Task.FromResult(Result.Failure<CashRegisterMovementDto>(
                DomainError.NotFound("CashRegister.NotFound", "No hay caja abierta.")));
        }

        var mv = CashRegisterMovement.CreateDeposit(shiftId, amount, concept, notes, utcNow, userId, userNameSnapshot);
        if (mv.IsFailure)
        {
            return Task.FromResult(Result.Failure<CashRegisterMovementDto>(mv.Error));
        }

        Movements.Add(mv.Value);
        return Task.FromResult(Result.Success(MapMovement(mv.Value)));
    }

    public Task<Result<CashRegisterMovementDto>> WithdrawCashAsync(
        WithdrawCashCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        var shift = Shifts.FirstOrDefault(s => s.Id == command.ShiftId && s.Status == CashRegisterShiftStatus.Open);
        if (shift is null)
        {
            return Task.FromResult(Result.Failure<CashRegisterMovementDto>(
                DomainError.NotFound("CashRegister.NotFound", "No hay caja abierta.")));
        }

        var available = BuildActiveDto(shift).CurrentAvailableCash;
        var amount = command.Amount;
        string? purchaseFolio = null;
        if (command.Reason == CashWithdrawalReason.PurchasePayment && command.PurchaseId.HasValue)
        {
            var purchase = UnpaidPurchases.FirstOrDefault(p => p.Id == command.PurchaseId.Value);
            if (purchase is null)
            {
                return Task.FromResult(Result.Failure<CashRegisterMovementDto>(
                    DomainError.NotFound("CashRegister.PurchaseNotFound", "Compra no encontrada.")));
            }

            amount = purchase.Total;
            purchaseFolio = purchase.FolioDisplay;
        }

        if (amount > available)
        {
            return Task.FromResult(Result.Failure<CashRegisterMovementDto>(
                DomainError.Validation("CashRegister.InsufficientCash", $"Efectivo insuficiente (${available:N2} disponibles).")));
        }

        var mv = CashRegisterMovement.CreateWithdrawal(
            shift.Id,
            command.Reason,
            amount,
            command.Concept,
            command.Notes,
            utcNow,
            command.UserId,
            command.UserNameSnapshot,
            command.PurchaseId,
            purchaseFolio,
            command.Reason == CashWithdrawalReason.OperatingExpense ? Guid.CreateVersion7() : null);

        if (mv.IsFailure)
        {
            return Task.FromResult(Result.Failure<CashRegisterMovementDto>(mv.Error));
        }

        Movements.Add(mv.Value);
        if (command.PurchaseId.HasValue)
        {
            UnpaidPurchases.RemoveAll(p => p.Id == command.PurchaseId.Value);
        }

        return Task.FromResult(Result.Success(MapMovement(mv.Value)));
    }

    public Task<Result<CashRegisterCutDetailDto>> CloseShiftAsync(
        CloseCashRegisterCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        var shift = Shifts.FirstOrDefault(s => s.Id == command.ShiftId);
        if (shift is null)
        {
            return Task.FromResult(Result.Failure<CashRegisterCutDetailDto>(
                DomainError.NotFound("CashRegister.NotFound", "No se encontró la caja.")));
        }

        var active = BuildActiveDto(shift);
        var closeRes = shift.Close(
            active.CurrentAvailableCash,
            active.ExpectedCard,
            active.ExpectedTransfer,
            command.CountedCash,
            command.CountedCard,
            command.CountedTransfer,
            command.ClosingNotes,
            utcNow);

        return Task.FromResult(closeRes.IsFailure
            ? Result.Failure<CashRegisterCutDetailDto>(closeRes.Error)
            : Result.Success(BuildDetail(shift)));
    }

    public Task<IReadOnlyList<CashRegisterCutListItemDto>> GetOpenShiftsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CashRegisterCutListItemDto> result = Shifts
            .Where(s => s.Status == CashRegisterShiftStatus.Open)
            .OrderByDescending(s => s.OpenedAtUtc)
            .Select(BuildListItem)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<PagedResult<CashRegisterCutListItemDto>> GetClosedShiftsPageAsync(PageRequest pageRequest, CancellationToken cancellationToken = default)
    {
        var all = Shifts
            .Where(s => s.Status == CashRegisterShiftStatus.Closed)
            .OrderByDescending(s => s.ClosedAtUtc)
            .Select(BuildListItem)
            .ToList();
        var size = pageRequest.NormalizedPageSize;
        var items = size is > 0
            ? all.Skip((pageRequest.NormalizedPageNumber - 1) * size.Value).Take(size.Value).ToList()
            : all;
        return Task.FromResult(new PagedResult<CashRegisterCutListItemDto>(items, all.Count, pageRequest.NormalizedPageNumber, size));
    }

    public Task<CashRegisterCutDetailDto?> GetCutDetailAsync(Guid shiftId, CancellationToken cancellationToken = default)
    {
        var shift = Shifts.FirstOrDefault(s => s.Id == shiftId);
        return Task.FromResult(shift is null ? null : BuildDetail(shift));
    }

    public Task<IReadOnlyList<UnpaidPurchaseOptionDto>> GetUnpaidCompletedPurchasesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<UnpaidPurchaseOptionDto>>(UnpaidPurchases.ToList());

    private ActiveCashRegisterDto BuildActiveDto(CashRegisterShift shift)
    {
        var detail = BuildDetail(shift);
        return new ActiveCashRegisterDto(
            shift.Id,
            shift.Folio,
            shift.FolioDisplay,
            shift.OpenedAtUtc,
            shift.UserId,
            shift.UserNameSnapshot,
            shift.OpeningFund,
            detail.ExpectedTotal.Cash,
            detail.ExpectedTotal.Card,
            detail.ExpectedTotal.Transfer);
    }

    private CashRegisterCutListItemDto BuildListItem(CashRegisterShift shift)
    {
        var d = BuildDetail(shift);
        return new CashRegisterCutListItemDto(
            shift.Id,
            shift.Folio,
            shift.FolioDisplay,
            shift.OpenedAtUtc,
            shift.ClosedAtUtc,
            shift.Status,
            shift.UserId,
            shift.UserNameSnapshot,
            shift.OpeningFund,
            d.ExpectedTotal,
            d.CountedTotal,
            d.DifferenceTotal);
    }

    private CashRegisterCutDetailDto BuildDetail(CashRegisterShift shift)
    {
        var mvs = Movements.Where(m => m.CashRegisterShiftId == shift.Id).ToList();
        var deposits = mvs.Where(m => m.Type == CashRegisterMovementType.CashDeposit).Select(MapMovement).ToList();
        var withdrawals = mvs.Where(m => m.Type == CashRegisterMovementType.CashWithdrawal).Select(MapMovement).ToList();
        var refunds = mvs.Where(m => m.Type == CashRegisterMovementType.SaleRefund).Select(MapMovement).ToList();

        var salesCash = ShiftSales.Where(s => s.ShiftId == shift.Id).Sum(s => s.Cash);
        var salesCard = ShiftSales.Where(s => s.ShiftId == shift.Id).Sum(s => s.Card);
        var salesTransfer = ShiftSales.Where(s => s.ShiftId == shift.Id).Sum(s => s.Transfer);

        var depCash = deposits.Sum(d => d.Amount);
        var wdCash = withdrawals.Sum(w => w.Amount);
        var refCash = refunds.Where(r => r.PaymentChannel == CashPaymentChannel.Cash).Sum(r => r.Amount);
        var refCard = refunds.Where(r => r.PaymentChannel == CashPaymentChannel.Card).Sum(r => r.Amount);
        var refTransfer = refunds.Where(r => r.PaymentChannel == CashPaymentChannel.Transfer).Sum(r => r.Amount);

        var expected = shift.Status == CashRegisterShiftStatus.Closed && shift.ExpectedCash.HasValue
            ? new CashRegisterChannelTotals(shift.ExpectedCash.Value, shift.ExpectedCard ?? 0m, shift.ExpectedTransfer ?? 0m)
            : new CashRegisterChannelTotals(shift.OpeningFund + depCash + salesCash - refCash - wdCash, salesCard - refCard, salesTransfer - refTransfer);

        var counted = shift.Status == CashRegisterShiftStatus.Closed && shift.CountedCash.HasValue
            ? new CashRegisterChannelTotals(shift.CountedCash.Value, shift.CountedCard ?? 0m, shift.CountedTransfer ?? 0m)
            : null;

        var diff = shift.Status == CashRegisterShiftStatus.Closed && shift.CashDifference.HasValue
            ? new CashRegisterChannelTotals(shift.CashDifference.Value, shift.CardDifference ?? 0m, shift.TransferDifference ?? 0m)
            : null;

        var settledSales = SettledSales
            .Where(s => s.ShiftId == shift.Id)
            .Select(s => s.Sale)
            .OrderByDescending(s => s.SoldAtUtc)
            .ThenByDescending(s => s.Folio)
            .ToList();

        return new CashRegisterCutDetailDto(
            shift.Id,
            shift.Folio,
            shift.FolioDisplay,
            shift.OpenedAtUtc,
            shift.ClosedAtUtc,
            shift.Status,
            shift.UserId,
            shift.UserNameSnapshot,
            shift.ClosingNotes,
            new CashRegisterChannelTotals(shift.OpeningFund, 0m, 0m),
            new CashRegisterChannelTotals(depCash, 0m, 0m),
            new CashRegisterChannelTotals(salesCash, salesCard, salesTransfer),
            new CashRegisterChannelTotals(refCash, refCard, refTransfer),
            new CashRegisterChannelTotals(wdCash, 0m, 0m),
            expected,
            counted,
            diff,
            deposits,
            refunds,
            withdrawals,
            settledSales);
    }

    private static CashRegisterMovementDto MapMovement(CashRegisterMovement m)
        => new(m.Id, m.CashRegisterShiftId, m.Type, m.WithdrawalReason, m.PaymentChannel, m.Amount, m.Concept, m.Notes, m.PurchaseId, m.PurchaseFolioSnapshot, m.ExpenseId, m.ExpenseCategoryNameSnapshot, m.SaleId, m.SaleFolioSnapshot, m.UserNameSnapshot, m.OccurredAtUtc);
}

internal sealed class FakeCashExpenseCategoryRepository : IExpenseRepository
{
    public List<ExpenseCategoryDto> Categories { get; } = [new(Guid.CreateVersion7(), "Servicios", true, 0)];

    public Task<IReadOnlyList<ExpenseCategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ExpenseCategoryDto>>(Categories.ToList());

    public Task<Result<Guid>> SaveCategoryAsync(SaveExpenseCategoryRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Success(Guid.NewGuid()));

    public Task<Result> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Success());

    public Task<ExpensesQueryResult> GetExpensesAsync(ExpensesFilter filter, PageRequest? pageRequest = null, CancellationToken cancellationToken = default)
        => Task.FromResult(new ExpensesQueryResult([], 0, 0m));

    public Task<Result<Guid>> SaveExpenseAsync(SaveExpenseRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Success(Guid.NewGuid()));

    public Task<Result> DeleteExpenseAsync(Guid expenseId, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Success());
}

internal sealed class FakeProfitByProductRepository : IProfitByProductRepository
{
    public List<ProfitByProductRowDto> Rows { get; } = [];

    public ProfitByProductFilter? LastFilter { get; private set; }

    public PageRequest? LastPageRequest { get; private set; }

    public Task<ProfitByProductResultDto> GetProfitByProductAsync(
        ProfitByProductFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
    {
        LastFilter = filter;
        LastPageRequest = pageRequest;

        IEnumerable<ProfitByProductRowDto> query = Rows;

        if (filter.OnlyWithoutSupplier)
        {
            query = query.Where(r => r.SupplierId is null);
        }
        else if (filter.SupplierId.HasValue)
        {
            query = query.Where(r => r.SupplierId == filter.SupplierId.Value);
        }

        if (filter.OnlyWithoutCategory)
        {
            query = query.Where(r => r.CategoryId is null);
        }
        else if (filter.CategoryId.HasValue)
        {
            query = query.Where(r => r.CategoryId == filter.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            query = query.Where(r =>
                (!string.IsNullOrWhiteSpace(r.Barcode) && r.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase))
                || r.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(r.SupplierName) && r.SupplierName.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(r.CategoryName) && r.CategoryName.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var filtered = query.ToList();
        var summary = new ProfitByProductSummaryDto(
            ProductsCount: filtered.Count,
            TotalUnitsSold: filtered.Sum(r => r.UnitsSold),
            TotalSales: filtered.Sum(r => r.SalesTotal),
            TotalCost: filtered.Sum(r => r.CostOfGoodsSold ?? 0m),
            TotalTax: filtered.Sum(r => r.TaxTotal),
            TotalProfit: filtered.Sum(r => r.Profit ?? 0m),
            ItemsWithoutCostCount: filtered.Sum(r => r.ItemsWithoutCostCount));

        var desc = pageRequest is null || string.IsNullOrWhiteSpace(pageRequest.SortBy)
            ? true
            : pageRequest.SortDirection == SortDirection.Descending;
        var sortBy = pageRequest?.SortBy?.Trim().ToLowerInvariant() ?? "profit";

        IEnumerable<ProfitByProductRowDto> ordered = sortBy switch
        {
            "barcode" => desc
                ? filtered.OrderByDescending(r => r.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                : filtered.OrderBy(r => r.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase),
            "product" => desc
                ? filtered.OrderByDescending(r => r.ProductName, StringComparer.OrdinalIgnoreCase)
                : filtered.OrderBy(r => r.ProductName, StringComparer.OrdinalIgnoreCase),
            "supplier" => desc
                ? filtered.OrderByDescending(r => r.SupplierName ?? "Sin proveedor", StringComparer.OrdinalIgnoreCase)
                : filtered.OrderBy(r => r.SupplierName ?? "Sin proveedor", StringComparer.OrdinalIgnoreCase),
            "category" => desc
                ? filtered.OrderByDescending(r => r.CategoryName ?? "Sin categoría", StringComparer.OrdinalIgnoreCase)
                : filtered.OrderBy(r => r.CategoryName ?? "Sin categoría", StringComparer.OrdinalIgnoreCase),
            "units" => desc ? filtered.OrderByDescending(r => r.UnitsSold) : filtered.OrderBy(r => r.UnitsSold),
            "sales" => desc ? filtered.OrderByDescending(r => r.SalesTotal) : filtered.OrderBy(r => r.SalesTotal),
            "cost" => desc
                ? filtered.OrderByDescending(r => r.CostOfGoodsSold.HasValue).ThenByDescending(r => r.CostOfGoodsSold ?? 0m)
                : filtered.OrderByDescending(r => r.CostOfGoodsSold.HasValue).ThenBy(r => r.CostOfGoodsSold ?? 0m),
            "tax" => desc ? filtered.OrderByDescending(r => r.TaxTotal) : filtered.OrderBy(r => r.TaxTotal),
            _ => desc
                ? filtered.OrderByDescending(r => r.Profit.HasValue).ThenByDescending(r => r.Profit ?? 0m)
                : filtered.OrderByDescending(r => r.Profit.HasValue).ThenBy(r => r.Profit ?? 0m),
        };

        var orderedList = ordered.ToList();
        var pageSize = pageRequest?.NormalizedPageSize;
        var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;
        var totalPages = pageSize is > 0 && orderedList.Count > 0
            ? (int)Math.Ceiling(orderedList.Count / (double)pageSize.Value)
            : 1;
        var clampedPage = Math.Clamp(requestedPage, 1, totalPages);
        var pagedRows = pageSize is > 0
            ? orderedList.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : orderedList;

        return Task.FromResult(new ProfitByProductResultDto(pagedRows, summary, orderedList.Count, clampedPage, pageSize));
    }
}
