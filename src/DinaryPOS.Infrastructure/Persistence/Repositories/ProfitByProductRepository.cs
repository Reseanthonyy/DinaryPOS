using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class ProfitByProductRepository : IProfitByProductRepository
{
    private const int SqlChunkSize = 500;

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public ProfitByProductRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<ProfitByProductResultDto> GetProfitByProductAsync(
        ProfitByProductFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            var pageSize = pageRequest?.NormalizedPageSize;
            var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;

            if (filter.FromUtc.HasValue && filter.ToUtc.HasValue && filter.FromUtc.Value > filter.ToUtc.Value)
            {
                return EmptyResult(pageSize);
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            IQueryable<Sale> salesQuery = db.Sales
                .AsNoTracking()
                .Where(s => s.Status == SaleStatus.Completed);

            if (filter.FromUtc.HasValue)
            {
                var fromUtc = filter.FromUtc.Value.ToUniversalTime();
                salesQuery = salesQuery.Where(s => s.SoldAtUtc >= fromUtc);
            }

            if (filter.ToUtc.HasValue)
            {
                var toUtc = filter.ToUtc.Value.ToUniversalTime();
                salesQuery = salesQuery.Where(s => s.SoldAtUtc <= toUtc);
            }

            var rawItems = await db.SaleItems
                .AsNoTracking()
                .Where(i => i.Quantity > i.ReturnedQuantity)
                .Join(
                    salesQuery,
                    i => i.SaleId,
                    s => s.Id,
                    (i, s) => new
                    {
                        i.ProductId,
                        i.ProductName,
                        i.BarcodeSnapshot,
                        i.UnitSymbol,
                        i.Quantity,
                        i.ReturnedQuantity,
                        i.UnitPrice,
                        i.DiscountPercent,
                        i.TaxRate,
                        i.Subtotal,
                        i.TaxAmount,
                        i.LineTotal,
                        i.PurchasePriceSnapshot,
                        i.Profit,
                        s.SoldAtUtc,
                    })
                .ToListAsync(cancellationToken);

            if (rawItems.Count == 0)
            {
                return EmptyResult(pageSize);
            }

            var productIds = rawItems
                .Select(i => i.ProductId)
                .Distinct()
                .ToList();

            var productMetadataById = new Dictionary<Guid, ProductMetadata>(productIds.Count);
            foreach (var chunk in productIds.Chunk(SqlChunkSize))
            {
                var chunkItems = await db.Products
                    .AsNoTracking()
                    .Where(p => chunk.Contains(p.Id))
                    .Select(p => new ProductMetadata(
                        p.Id,
                        p.Name,
                        p.Barcode,
                        p.IsActive,
                        p.SupplierId,
                        p.Supplier != null ? p.Supplier.Name : null,
                        p.CategoryId,
                        p.Category != null ? p.Category.Name : null))
                    .ToListAsync(cancellationToken);

                foreach (var meta in chunkItems)
                {
                    productMetadataById[meta.Id] = meta;
                }
            }

            var accumulators = new Dictionary<Guid, ProductAccumulator>();
            foreach (var item in rawItems)
            {
                var activeQty = Math.Max(0m, item.Quantity - item.ReturnedQuantity);
                if (activeQty <= 0m)
                {
                    continue;
                }

                if (!accumulators.TryGetValue(item.ProductId, out var acc))
                {
                    acc = new ProductAccumulator
                    {
                        ProductName = item.ProductName,
                        BarcodeSnapshot = item.BarcodeSnapshot,
                        UnitSymbol = item.UnitSymbol,
                        LatestSoldAtUtc = item.SoldAtUtc,
                    };
                    accumulators[item.ProductId] = acc;
                }
                else if (item.SoldAtUtc >= acc.LatestSoldAtUtc)
                {
                    acc.ProductName = item.ProductName;
                    acc.BarcodeSnapshot = item.BarcodeSnapshot;
                    acc.UnitSymbol = item.UnitSymbol;
                    acc.LatestSoldAtUtc = item.SoldAtUtc;
                }

                decimal lineSubtotal;
                decimal lineTax;
                decimal lineTotal;

                if (item.ReturnedQuantity > 0m)
                {
                    var activeAmounts = SalePricingCalculator.CalculateLine(
                        activeQty,
                        item.UnitPrice,
                        item.DiscountPercent,
                        item.TaxRate);
                    lineSubtotal = activeAmounts.Subtotal;
                    lineTax = activeAmounts.TaxAmount;
                    lineTotal = activeAmounts.LineTotal;
                }
                else
                {
                    lineSubtotal = item.Subtotal;
                    lineTax = item.TaxAmount;
                    lineTotal = item.LineTotal;
                }

                acc.UnitsSold += activeQty;
                acc.SubtotalTotal += lineSubtotal;
                acc.TaxTotal += lineTax;
                acc.SalesTotal += lineTotal;

                if (item.PurchasePriceSnapshot is > 0m)
                {
                    var lineCost = SalePricingCalculator.RoundCurrency(item.PurchasePriceSnapshot.Value * activeQty);
                    var lineProfit = item.ReturnedQuantity > 0m || !item.Profit.HasValue
                        ? SalePricingCalculator.RoundCurrency(lineSubtotal - lineCost)
                        : item.Profit.Value;

                    acc.CostOfGoodsSold += lineCost;
                    acc.Profit += lineProfit;
                    acc.ItemsWithCostCount++;
                }
                else
                {
                    acc.ItemsWithoutCostCount++;
                }
            }

            var rows = new List<ProfitByProductRowDto>(accumulators.Count);
            foreach (var (productId, acc) in accumulators)
            {
                productMetadataById.TryGetValue(productId, out var meta);

                rows.Add(new ProfitByProductRowDto(
                    ProductId: productId,
                    Barcode: meta?.Barcode ?? acc.BarcodeSnapshot,
                    ProductName: meta?.Name ?? acc.ProductName,
                    UnitSymbol: acc.UnitSymbol,
                    IsProductActive: meta?.IsActive ?? false,
                    SupplierId: meta?.SupplierId,
                    SupplierName: meta?.SupplierName,
                    CategoryId: meta?.CategoryId,
                    CategoryName: meta?.CategoryName,
                    UnitsSold: SalePricingCalculator.RoundQuantity(acc.UnitsSold),
                    SubtotalTotal: SalePricingCalculator.RoundCurrency(acc.SubtotalTotal),
                    TaxTotal: SalePricingCalculator.RoundCurrency(acc.TaxTotal),
                    SalesTotal: SalePricingCalculator.RoundCurrency(acc.SalesTotal),
                    CostOfGoodsSold: acc.ItemsWithCostCount > 0
                        ? SalePricingCalculator.RoundCurrency(acc.CostOfGoodsSold)
                        : null,
                    Profit: acc.ItemsWithCostCount > 0
                        ? SalePricingCalculator.RoundCurrency(acc.Profit)
                        : null,
                    ItemsWithoutCostCount: acc.ItemsWithoutCostCount));
            }

            IEnumerable<ProfitByProductRowDto> filtered = rows;

            if (filter.OnlyWithoutSupplier)
            {
                filtered = filtered.Where(r => r.SupplierId is null);
            }
            else if (filter.SupplierId.HasValue)
            {
                var supplierId = filter.SupplierId.Value;
                filtered = filtered.Where(r => r.SupplierId == supplierId);
            }

            if (filter.OnlyWithoutCategory)
            {
                filtered = filtered.Where(r => r.CategoryId is null);
            }
            else if (filter.CategoryId.HasValue)
            {
                var categoryId = filter.CategoryId.Value;
                filtered = filtered.Where(r => r.CategoryId == categoryId);
            }

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                filtered = filtered.Where(r =>
                    SearchTextHelper.Matches(r.Barcode, term)
                    || SearchTextHelper.Matches(r.ProductName, term)
                    || SearchTextHelper.Matches(r.SupplierName, term)
                    || SearchTextHelper.Matches(r.CategoryName, term));
            }

            var filteredList = filtered.ToList();

            var summary = new ProfitByProductSummaryDto(
                ProductsCount: filteredList.Count,
                TotalUnitsSold: SalePricingCalculator.RoundQuantity(filteredList.Sum(r => r.UnitsSold)),
                TotalSales: SalePricingCalculator.RoundCurrency(filteredList.Sum(r => r.SalesTotal)),
                TotalCost: SalePricingCalculator.RoundCurrency(filteredList.Sum(r => r.CostOfGoodsSold ?? 0m)),
                TotalTax: SalePricingCalculator.RoundCurrency(filteredList.Sum(r => r.TaxTotal)),
                TotalProfit: SalePricingCalculator.RoundCurrency(filteredList.Sum(r => r.Profit ?? 0m)),
                ItemsWithoutCostCount: filteredList.Sum(r => r.ItemsWithoutCostCount));

            var sortBy = string.IsNullOrWhiteSpace(pageRequest?.SortBy)
                ? "profit"
                : pageRequest.SortBy.Trim().ToLowerInvariant();

            var descending = pageRequest is null || string.IsNullOrWhiteSpace(pageRequest.SortBy)
                ? true
                : pageRequest.SortDirection == SortDirection.Descending;

            var sortedRows = ApplySort(filteredList, sortBy, descending).ToList();

            var totalCount = sortedRows.Count;
            var totalPages = pageSize is > 0 && totalCount > 0
                ? (int)Math.Ceiling(totalCount / (double)pageSize.Value)
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);
            var pagedRows = pageSize is > 0
                ? sortedRows.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
                : sortedRows;

            return new ProfitByProductResultDto(
                Rows: pagedRows,
                Summary: summary,
                TotalCount: totalCount,
                PageNumber: clampedPage,
                PageSize: pageSize);
        }, cancellationToken);
    }

    private static IOrderedEnumerable<ProfitByProductRowDto> ApplySort(
        IEnumerable<ProfitByProductRowDto> rows,
        string sortBy,
        bool descending)
    {
        var ordered = sortBy switch
        {
            "barcode" => descending
                ? rows.OrderBy(r => string.IsNullOrWhiteSpace(r.Barcode))
                    .ThenByDescending(r => r.Barcode ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(r => string.IsNullOrWhiteSpace(r.Barcode))
                    .ThenBy(r => r.Barcode ?? string.Empty, StringComparer.CurrentCultureIgnoreCase),

            "product" => descending
                ? rows.OrderByDescending(r => r.ProductName, StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(r => r.ProductName, StringComparer.CurrentCultureIgnoreCase),

            "supplier" => descending
                ? rows.OrderByDescending(r => r.SupplierName ?? "Sin proveedor", StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(r => r.SupplierName ?? "Sin proveedor", StringComparer.CurrentCultureIgnoreCase),

            "category" => descending
                ? rows.OrderByDescending(r => r.CategoryName ?? "Sin categoría", StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(r => r.CategoryName ?? "Sin categoría", StringComparer.CurrentCultureIgnoreCase),

            "units" => descending
                ? rows.OrderByDescending(r => r.UnitsSold)
                : rows.OrderBy(r => r.UnitsSold),

            "sales" => descending
                ? rows.OrderByDescending(r => r.SalesTotal)
                : rows.OrderBy(r => r.SalesTotal),

            "cost" => descending
                ? rows.OrderByDescending(r => r.CostOfGoodsSold.HasValue)
                    .ThenByDescending(r => r.CostOfGoodsSold ?? 0m)
                : rows.OrderByDescending(r => r.CostOfGoodsSold.HasValue)
                    .ThenBy(r => r.CostOfGoodsSold ?? 0m),

            "tax" => descending
                ? rows.OrderByDescending(r => r.TaxTotal)
                : rows.OrderBy(r => r.TaxTotal),

            _ => descending
                ? rows.OrderByDescending(r => r.Profit.HasValue)
                    .ThenByDescending(r => r.Profit ?? 0m)
                : rows.OrderByDescending(r => r.Profit.HasValue)
                    .ThenBy(r => r.Profit ?? 0m),
        };

        return ordered
            .ThenByDescending(r => r.SalesTotal)
            .ThenBy(r => r.ProductName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.ProductId);
    }

    private static ProfitByProductResultDto EmptyResult(int? pageSize)
        => new(
            Rows: [],
            Summary: new ProfitByProductSummaryDto(0, 0m, 0m, 0m, 0m, 0m, 0),
            TotalCount: 0,
            PageNumber: 1,
            PageSize: pageSize);

    private sealed record ProductMetadata(
        Guid Id,
        string Name,
        string? Barcode,
        bool IsActive,
        Guid? SupplierId,
        string? SupplierName,
        Guid? CategoryId,
        string? CategoryName);

    private sealed class ProductAccumulator
    {
        public string ProductName { get; set; } = string.Empty;

        public string? BarcodeSnapshot { get; set; }

        public string UnitSymbol { get; set; } = "pz";

        public DateTimeOffset LatestSoldAtUtc { get; set; }

        public decimal UnitsSold { get; set; }

        public decimal SubtotalTotal { get; set; }

        public decimal TaxTotal { get; set; }

        public decimal SalesTotal { get; set; }

        public decimal CostOfGoodsSold { get; set; }

        public decimal Profit { get; set; }

        public int ItemsWithCostCount { get; set; }

        public int ItemsWithoutCostCount { get; set; }
    }
}
