using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class InventoryRepository : IInventoryRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public InventoryRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record ProductSearchCandidate(
        Guid Id,
        string Name,
        string? Barcode,
        string? LocationReference,
        string? Description,
        string? CategoryName,
        string? SupplierName,
        decimal? PurchasePrice,
        decimal SalePrice,
        decimal? MinStock,
        decimal CurrentStock,
        bool IsActive);

    public async Task<IReadOnlyList<Product>> GetProductsAsync(
        ProductFilter filter,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var query = ApplyFilters(db.Products.AsNoTracking(), filter);

            var list = await ApplyDatabaseSort(query, filter.SortBy, filter.SortDirection)
                .AsSplitQuery()
                .Include(p => p.UnitOfMeasure)
                .Include(p => p.Category)
                .Include(p => p.Supplier)
                .Include(p => p.SalesGroupLinks)
                    .ThenInclude(l => l.SalesGroup)
                .ToListAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                list = list.Where(p => MatchesSearchTerm(p, term)).ToList();
            }

            return (IReadOnlyList<Product>)list;
        }, cancellationToken);
    }

    public async Task<(PagedResult<Product> Page, int LowStockCount)> GetProductsPageAsync(
        ProductFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = ApplyFilters(db.Products.AsNoTracking(), filter);
            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);

                // Phase 1: Lightweight scalar projection (avoids loading 3,500+ full entities and split-query joins)
                var candidates = await baseQuery
                    .Select(p => new ProductSearchCandidate(
                        p.Id,
                        p.Name,
                        p.Barcode,
                        p.LocationReference,
                        p.Description,
                        p.Category != null ? p.Category.Name : null,
                        p.Supplier != null ? p.Supplier.Name : null,
                        p.PurchasePrice,
                        p.SalePrice,
                        p.MinStock,
                        p.CurrentStock,
                        p.IsActive))
                    .ToListAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var matched = candidates.Where(c => MatchesCandidate(c, term)).ToList();
                var totalMatched = matched.Count;
                var lowStockMatched = matched.Count(c =>
                    c.IsActive && c.MinStock.HasValue && c.CurrentStock <= c.MinStock.Value);

                var totalMatchedPages = pageSize is > 0
                    ? Math.Max(1, (int)Math.Ceiling(totalMatched / (double)pageSize.Value))
                    : 1;
                var clampedMatchedPage = Math.Clamp(requestedPage, 1, totalMatchedPages);

                IEnumerable<ProductSearchCandidate> sorted = ApplyCandidateSort(matched, filter.SortBy, filter.SortDirection);
                if (pageSize is > 0)
                {
                    sorted = sorted.Skip((clampedMatchedPage - 1) * pageSize.Value).Take(pageSize.Value);
                }

                var pageIds = sorted.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return (
                        new PagedResult<Product>([], totalMatched, clampedMatchedPage, pageSize),
                        lowStockMatched);
                }

                // Phase 2: Hydrate ONLY the current page's products (chunked for 'Todos' to stay within SQLite parameter limits)
                var hydratedMap = new Dictionary<Guid, Product>(pageIds.Count);
                const int SqlChunkSize = 500;
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkProducts = await db.Products
                        .AsNoTracking()
                        .AsSplitQuery()
                        .Include(p => p.UnitOfMeasure)
                        .Include(p => p.Category)
                        .Include(p => p.Supplier)
                        .Include(p => p.SalesGroupLinks)
                            .ThenInclude(l => l.SalesGroup)
                        .Where(p => chunkIds.Contains(p.Id))
                        .ToListAsync(cancellationToken);

                    foreach (var prod in chunkProducts)
                    {
                        hydratedMap[prod.Id] = prod;
                    }
                }

                var orderedPageItems = new List<Product>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var prod))
                    {
                        orderedPageItems.Add(prod);
                    }
                }

                return (
                    new PagedResult<Product>(orderedPageItems, totalMatched, clampedMatchedPage, pageSize),
                    lowStockMatched);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var lowStockCount = await baseQuery.CountAsync(
                p => p.IsActive && p.MinStock.HasValue && p.CurrentStock <= p.MinStock.Value,
                cancellationToken);

            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            var sortedQuery = ApplyDatabaseSort(baseQuery, filter.SortBy, filter.SortDirection)
                .AsSplitQuery()
                .Include(p => p.UnitOfMeasure)
                .Include(p => p.Category)
                .Include(p => p.Supplier)
                .Include(p => p.SalesGroupLinks)
                    .ThenInclude(l => l.SalesGroup);

            IQueryable<Product> pagedQuery = pageSize is > 0
                ? sortedQuery.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value)
                : sortedQuery;

            var items = totalCount == 0
                ? []
                : await pagedQuery.ToListAsync(cancellationToken);

            return (
                new PagedResult<Product>(items, totalCount, clampedPage, pageSize),
                lowStockCount);
        }, cancellationToken);
    }

    private static IQueryable<Product> ApplyFilters(IQueryable<Product> query, ProductFilter filter)
    {
        query = filter.Status switch
        {
            ProductStatusFilter.ActiveOnly => query.Where(p => p.IsActive),
            ProductStatusFilter.InactiveOnly => query.Where(p => !p.IsActive),
            ProductStatusFilter.LowStockOnly => query.Where(p => p.IsActive && p.MinStock.HasValue && p.CurrentStock <= p.MinStock.Value),
            _ => query,
        };

        if (filter.CategoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (filter.SalesGroupId.HasValue)
        {
            var groupId = filter.SalesGroupId.Value;
            query = query.Where(p => p.SalesGroupLinks.Any(l => l.SalesGroupId == groupId));
        }

        if (filter.SupplierId.HasValue)
        {
            query = query.Where(p => p.SupplierId == filter.SupplierId.Value);
        }

        return query;
    }

    private static bool MatchesCandidate(ProductSearchCandidate c, string term) =>
        SearchTextHelper.Matches(c.Name, term) ||
        SearchTextHelper.Matches(c.Barcode, term) ||
        SearchTextHelper.Matches(c.LocationReference, term) ||
        SearchTextHelper.Matches(c.Description, term) ||
        SearchTextHelper.Matches(c.CategoryName, term) ||
        SearchTextHelper.Matches(c.SupplierName, term);

    private static bool MatchesSearchTerm(Product p, string term) =>
        SearchTextHelper.Matches(p.Name, term) ||
        SearchTextHelper.Matches(p.Barcode, term) ||
        SearchTextHelper.Matches(p.LocationReference, term) ||
        SearchTextHelper.Matches(p.Description, term) ||
        SearchTextHelper.Matches(p.Category?.Name, term) ||
        SearchTextHelper.Matches(p.Supplier?.Name, term);

    private static IQueryable<Product> ApplyDatabaseSort(
        IQueryable<Product> query,
        ProductSortColumn sortBy,
        SortDirection direction)
    {
        var asc = direction == SortDirection.Ascending;

        // Cast decimal values to double for SQLite ORDER BY translation, and terminate with .ThenBy(p => p.Id)
        return (sortBy, asc) switch
        {
            (ProductSortColumn.Barcode, true) => query.OrderBy(p => EF.Functions.Collate(p.Barcode ?? string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.Barcode, false) => query.OrderByDescending(p => EF.Functions.Collate(p.Barcode ?? string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.Supplier, true) => query.OrderBy(p => EF.Functions.Collate(p.Supplier != null ? p.Supplier.Name : string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.Supplier, false) => query.OrderByDescending(p => EF.Functions.Collate(p.Supplier != null ? p.Supplier.Name : string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.PurchasePrice, true) => query.OrderBy(p => (double)(p.PurchasePrice ?? 0m)).ThenBy(p => p.Id),
            (ProductSortColumn.PurchasePrice, false) => query.OrderByDescending(p => (double)(p.PurchasePrice ?? 0m)).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, true) => query.OrderBy(p => (double)p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, false) => query.OrderByDescending(p => (double)p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.MinStock, true) => query.OrderBy(p => (double)(p.MinStock ?? 0m)).ThenBy(p => p.Id),
            (ProductSortColumn.MinStock, false) => query.OrderByDescending(p => (double)(p.MinStock ?? 0m)).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, true) => query.OrderBy(p => (double)p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, false) => query.OrderByDescending(p => (double)p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.LocationReference, true) => query.OrderBy(p => EF.Functions.Collate(p.LocationReference ?? string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.LocationReference, false) => query.OrderByDescending(p => EF.Functions.Collate(p.LocationReference ?? string.Empty, "NOCASE")).ThenBy(p => p.Id),
            (ProductSortColumn.Name, false) => query.OrderByDescending(p => EF.Functions.Collate(p.Name, "NOCASE")).ThenBy(p => p.Id),
            _ => query.OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE")).ThenBy(p => p.Id),
        };
    }

    private static IOrderedEnumerable<ProductSearchCandidate> ApplyCandidateSort(
        IEnumerable<ProductSearchCandidate> items,
        ProductSortColumn sortBy,
        SortDirection direction)
    {
        var asc = direction == SortDirection.Ascending;

        return (sortBy, asc) switch
        {
            (ProductSortColumn.Barcode, true) => items.OrderBy(p => p.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.Barcode, false) => items.OrderByDescending(p => p.Barcode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.Supplier, true) => items.OrderBy(p => p.SupplierName ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.Supplier, false) => items.OrderByDescending(p => p.SupplierName ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.PurchasePrice, true) => items.OrderBy(p => p.PurchasePrice ?? 0m).ThenBy(p => p.Id),
            (ProductSortColumn.PurchasePrice, false) => items.OrderByDescending(p => p.PurchasePrice ?? 0m).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, true) => items.OrderBy(p => p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.SalePrice, false) => items.OrderByDescending(p => p.SalePrice).ThenBy(p => p.Id),
            (ProductSortColumn.MinStock, true) => items.OrderBy(p => p.MinStock ?? 0m).ThenBy(p => p.Id),
            (ProductSortColumn.MinStock, false) => items.OrderByDescending(p => p.MinStock ?? 0m).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, true) => items.OrderBy(p => p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.CurrentStock, false) => items.OrderByDescending(p => p.CurrentStock).ThenBy(p => p.Id),
            (ProductSortColumn.LocationReference, true) => items.OrderBy(p => p.LocationReference ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.LocationReference, false) => items.OrderByDescending(p => p.LocationReference ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            (ProductSortColumn.Name, false) => items.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
            _ => items.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
        };
    }

    public async Task<Product?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Include(p => p.SalesGroupLinks)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<bool> ActiveBarcodeExistsAsync(
        string barcode,
        Guid? excludeProductId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.Barcode == barcode);

        if (excludeProductId.HasValue)
        {
            query = query.Where(p => p.Id != excludeProductId.Value);
        }

        return await query.AnyAsync(cancellationToken);
    }

    public async Task AddProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.Products
            .Include(p => p.SalesGroupLinks)
            .FirstOrDefaultAsync(p => p.Id == product.Id, cancellationToken);

        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(product);

        var desiredGroupIds = product.SalesGroupLinks.Select(l => l.SalesGroupId).ToHashSet();
        var toRemove = existing.SalesGroupLinks
            .Where(l => !desiredGroupIds.Contains(l.SalesGroupId))
            .ToList();

        if (toRemove.Count > 0)
        {
            db.SalesGroupProducts.RemoveRange(toRemove);
        }

        var existingGroupIds = existing.SalesGroupLinks.Select(l => l.SalesGroupId).ToHashSet();
        foreach (var link in product.SalesGroupLinks)
        {
            if (!existingGroupIds.Contains(link.SalesGroupId))
            {
                db.SalesGroupProducts.Add(new SalesGroupProduct
                {
                    ProductId = product.Id,
                    SalesGroupId = link.SalesGroupId,
                    DisplayOrder = link.DisplayOrder,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var units = await db.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => u.IsActive)
            .OrderByDescending(u => u.IsDefault)
            .ThenBy(u => u.Name)
            .Select(u => new UnitLookupDto(u.Id, u.Name, u.Symbol, u.IsDefault))
            .ToListAsync(cancellationToken);

        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItemDto(c.Id, c.Name))
            .ToListAsync(cancellationToken);

        var suppliers = await db.Suppliers
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new LookupItemDto(s.Id, s.Name))
            .ToListAsync(cancellationToken);

        var salesGroups = await db.SalesGroups
            .AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.DisplayOrder)
            .ThenBy(g => g.Name)
            .Select(g => new SalesGroupLookupDto(g.Id, g.Name, g.ColorHex, g.IsSystem))
            .ToListAsync(cancellationToken);

        return new InventoryLookupsDto(units, categories, suppliers, salesGroups);
    }

    public async Task<Guid> GetDefaultUnitIdAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var defaultId = await db.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => u.IsActive && u.IsDefault)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return defaultId != Guid.Empty ? defaultId : DatabaseInitializer.DefaultPieceUnitId;
    }

    public async Task<bool> CategoryNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var names = await db.Categories.AsNoTracking().Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task AddCategoryAsync(Category category, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var names = await db.Suppliers.AsNoTracking().Select(s => s.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SalesGroupNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var names = await db.SalesGroups.AsNoTracking().Select(g => g.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task<int> GetNextSalesGroupDisplayOrderAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var max = await db.SalesGroups
            .AsNoTracking()
            .Select(g => (int?)g.DisplayOrder)
            .MaxAsync(cancellationToken);
        return (max ?? -1) + 1;
    }

    public async Task AddSalesGroupAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.SalesGroups.Add(salesGroup);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result<BulkUpdateProductsResult>> BulkUpdateProductsAsync(
        BulkUpdateProductsRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            List<Guid> targetIds;
            if (!request.Selection.ApplyToFilter)
            {
                targetIds = request.Selection.SelectedIds.Distinct().ToList();
            }
            else
            {
                var filter = request.Selection.Filter ?? new ProductFilter();
                var baseQuery = ApplyFilters(db.Products.AsNoTracking(), filter);

                if (!string.IsNullOrWhiteSpace(filter.SearchText))
                {
                    var term = SearchTextHelper.Normalize(filter.SearchText);
                    var candidates = await baseQuery
                        .Select(p => new ProductSearchCandidate(
                            p.Id,
                            p.Name,
                            p.Barcode,
                            p.LocationReference,
                            p.Description,
                            p.Category != null ? p.Category.Name : null,
                            p.Supplier != null ? p.Supplier.Name : null,
                            p.PurchasePrice,
                            p.SalePrice,
                            p.MinStock,
                            p.CurrentStock,
                            p.IsActive))
                        .ToListAsync(cancellationToken);

                    targetIds = candidates.Where(c => MatchesCandidate(c, term)).Select(c => c.Id).ToList();
                }
                else
                {
                    targetIds = await baseQuery.Select(p => p.Id).ToListAsync(cancellationToken);
                }

                if (request.Selection.ExcludedIds is { Count: > 0 } excluded)
                {
                    var excludedSet = excluded.ToHashSet();
                    targetIds = targetIds.Where(id => !excludedSet.Contains(id)).ToList();
                }
            }

            if (targetIds.Count == 0)
            {
                return Result.Success(new BulkUpdateProductsResult(0));
            }

            switch (request.Action)
            {
                case BulkProductActionType.AssignSupplier when request.TargetId.HasValue:
                    if (!await db.Suppliers.AsNoTracking().AnyAsync(s => s.Id == request.TargetId.Value, cancellationToken))
                    {
                        return Result.Failure<BulkUpdateProductsResult>(
                            DomainError.NotFound("Inventory.SupplierNotFound", "El proveedor seleccionado no existe."));
                    }

                    break;

                case BulkProductActionType.ChangeUnitOfMeasure:
                    if (!request.TargetId.HasValue ||
                        !await db.UnitsOfMeasure.AsNoTracking().AnyAsync(u => u.Id == request.TargetId.Value && u.IsActive, cancellationToken))
                    {
                        return Result.Failure<BulkUpdateProductsResult>(
                            DomainError.NotFound("Inventory.UnitNotFound", "La unidad de medida seleccionada no existe."));
                    }

                    break;

                case BulkProductActionType.AssignCategory when request.TargetId.HasValue:
                    if (!await db.Categories.AsNoTracking().AnyAsync(c => c.Id == request.TargetId.Value, cancellationToken))
                    {
                        return Result.Failure<BulkUpdateProductsResult>(
                            DomainError.NotFound("Inventory.CategoryNotFound", "La categoría seleccionada no existe."));
                    }

                    break;

                case BulkProductActionType.AddToSalesGroup:
                    if (!request.TargetId.HasValue ||
                        !await db.SalesGroups.AsNoTracking().AnyAsync(g => g.Id == request.TargetId.Value && g.IsActive, cancellationToken))
                    {
                        return Result.Failure<BulkUpdateProductsResult>(
                            DomainError.NotFound("Inventory.SalesGroupNotFound", "El grupo de venta seleccionado no existe."));
                    }

                    break;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var affectedCount = 0;
            const int ChunkSize = 500;

            for (var offset = 0; offset < targetIds.Count; offset += ChunkSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunkIds = targetIds.GetRange(offset, Math.Min(ChunkSize, targetIds.Count - offset));

                switch (request.Action)
                {
                    case BulkProductActionType.AssignSupplier:
                        affectedCount += await db.Products
                            .Where(p => chunkIds.Contains(p.Id))
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(p => p.SupplierId, request.TargetId)
                                .SetProperty(p => p.UpdatedAtUtc, utcNow),
                                cancellationToken);
                        break;

                    case BulkProductActionType.ChangeUnitOfMeasure:
                        affectedCount += await db.Products
                            .Where(p => chunkIds.Contains(p.Id))
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(p => p.UnitOfMeasureId, request.TargetId!.Value)
                                .SetProperty(p => p.UpdatedAtUtc, utcNow),
                                cancellationToken);
                        break;

                    case BulkProductActionType.AssignCategory:
                        affectedCount += await db.Products
                            .Where(p => chunkIds.Contains(p.Id))
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(p => p.CategoryId, request.TargetId)
                                .SetProperty(p => p.UpdatedAtUtc, utcNow),
                                cancellationToken);
                        break;

                    case BulkProductActionType.SoftDelete:
                        affectedCount += await db.Products
                            .Where(p => chunkIds.Contains(p.Id) && p.IsActive)
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(p => p.IsActive, false)
                                .SetProperty(p => p.UpdatedAtUtc, utcNow),
                                cancellationToken);
                        break;

                    case BulkProductActionType.AddToSalesGroup:
                        var groupId = request.TargetId!.Value;
                        var alreadyLinked = await db.SalesGroupProducts
                            .AsNoTracking()
                            .Where(l => l.SalesGroupId == groupId && chunkIds.Contains(l.ProductId))
                            .Select(l => l.ProductId)
                            .ToListAsync(cancellationToken);
                        var linkedSet = alreadyLinked.ToHashSet();

                        var addedInChunk = 0;
                        foreach (var productId in chunkIds)
                        {
                            if (!linkedSet.Contains(productId))
                            {
                                db.SalesGroupProducts.Add(new SalesGroupProduct
                                {
                                    SalesGroupId = groupId,
                                    ProductId = productId,
                                    DisplayOrder = 0,
                                });
                                addedInChunk++;
                            }
                        }

                        if (addedInChunk > 0)
                        {
                            await db.SaveChangesAsync(cancellationToken);
                            db.ChangeTracker.Clear();
                            affectedCount += addedInChunk;
                        }

                        break;
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new BulkUpdateProductsResult(affectedCount));
        }, cancellationToken);
    }
}
