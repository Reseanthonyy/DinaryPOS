using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class CatalogImportRepository : ICatalogImportRepository
{
    private const int BatchSize = 250;

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public CatalogImportRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<CatalogImportLookupSnapshot> GetExistingSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var activeProducts = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive && p.Barcode != null && p.Barcode != string.Empty)
                .Select(p => new { p.Id, p.Name, Barcode = p.Barcode! })
                .ToListAsync(cancellationToken);

            var barcodeMap = new Dictionary<string, ExistingProductBarcodeInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in activeProducts)
            {
                var normalizedBarcode = item.Barcode.Trim();
                if (!string.IsNullOrEmpty(normalizedBarcode) && !barcodeMap.ContainsKey(normalizedBarcode))
                {
                    barcodeMap[normalizedBarcode] = new ExistingProductBarcodeInfo(item.Id, item.Name);
                }
            }

            var supplierNames = await db.Suppliers
                .AsNoTracking()
                .Select(s => s.Name)
                .ToListAsync(cancellationToken);

            var categoryNames = await db.Categories
                .AsNoTracking()
                .Select(c => c.Name)
                .ToListAsync(cancellationToken);

            return new CatalogImportLookupSnapshot(
                ActiveBarcodes: barcodeMap,
                NormalizedSupplierNames: supplierNames.Select(CatalogImportAnalyzer.NormalizeKey).ToHashSet(StringComparer.Ordinal),
                NormalizedCategoryNames: categoryNames.Select(CatalogImportAnalyzer.NormalizeKey).ToHashSet(StringComparer.Ordinal));
        }, cancellationToken);
    }

    public async Task<Result<ImportProductsSummaryDto>> ImportProductsAsync(
        ImportProductsBatchRequest request,
        DateTimeOffset utcNow,
        IProgress<CatalogImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            var totalRows = request.Rows.Count;
            progress?.Report(new CatalogImportProgress("Preparando importación...", 0, totalRows, IsIndeterminate: true));

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var previousAutoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            try
            {
                var defaultUnitId = await db.UnitsOfMeasure
                    .AsNoTracking()
                    .OrderByDescending(u => u.IsDefault)
                    .ThenBy(u => u.Name)
                    .Select(u => u.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (defaultUnitId == Guid.Empty)
                {
                    return Result.Failure<ImportProductsSummaryDto>(
                        DomainError.NotFound("CatalogImport.NoDefaultUnit", "No hay unidades de medida configuradas en el sistema."));
                }

                var units = await db.UnitsOfMeasure
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);

                var unitMap = new Dictionary<string, Guid>(StringComparer.Ordinal);
                foreach (var unit in units)
                {
                    unitMap[CatalogImportAnalyzer.NormalizeKey(unit.Name)] = unit.Id;
                    unitMap[CatalogImportAnalyzer.NormalizeKey(unit.Symbol)] = unit.Id;
                }

                var supplierIdMap = new Dictionary<string, Guid>(StringComparer.Ordinal);
                var existingSuppliers = await db.Suppliers
                    .AsNoTracking()
                    .Select(s => new { s.Id, s.Name })
                    .ToListAsync(cancellationToken);
                foreach (var s in existingSuppliers)
                {
                    supplierIdMap.TryAdd(CatalogImportAnalyzer.NormalizeKey(s.Name), s.Id);
                }

                var categoryIdMap = new Dictionary<string, Guid>(StringComparer.Ordinal);
                var existingCategories = await db.Categories
                    .AsNoTracking()
                    .Select(c => new { c.Id, c.Name })
                    .ToListAsync(cancellationToken);
                foreach (var c in existingCategories)
                {
                    categoryIdMap.TryAdd(CatalogImportAnalyzer.NormalizeKey(c.Name), c.Id);
                }

                var activeByBarcode = await db.Products
                    .AsNoTracking()
                    .Where(p => p.IsActive && p.Barcode != null && p.Barcode != string.Empty)
                    .Select(p => new { p.Id, Barcode = p.Barcode! })
                    .ToListAsync(cancellationToken);

                var existingBarcodeToId = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
                foreach (var prod in activeByBarcode)
                {
                    var normalizedBarcode = prod.Barcode.Trim();
                    if (!string.IsNullOrEmpty(normalizedBarcode))
                    {
                        existingBarcodeToId.TryAdd(normalizedBarcode, prod.Id);
                    }
                }

                progress?.Report(new CatalogImportProgress("Preparando proveedores y categorías...", 0, totalRows, IsIndeterminate: true));

                var createdSuppliersCount = 0;
                var createdCategoriesCount = 0;
                var createdLookups = false;

                foreach (var row in request.Rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var cleanName = row.Name?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(cleanName))
                    {
                        continue;
                    }

                    var cleanBarcode = CatalogImportAnalyzer.NormalizeBarcode(row.Barcode);
                    if (cleanBarcode is not null &&
                        existingBarcodeToId.ContainsKey(cleanBarcode) &&
                        request.Mode == DuplicateBarcodeMode.SkipExisting)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(row.SupplierName))
                    {
                        var supplierKey = CatalogImportAnalyzer.NormalizeKey(row.SupplierName);
                        if (!string.IsNullOrEmpty(supplierKey) && !supplierIdMap.ContainsKey(supplierKey))
                        {
                            var createSup = Supplier.Create(row.SupplierName.Trim(), null, null, null, null, utcNow);
                            if (createSup.IsSuccess)
                            {
                                db.Suppliers.Add(createSup.Value);
                                supplierIdMap[supplierKey] = createSup.Value.Id;
                                createdSuppliersCount++;
                                createdLookups = true;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(row.CategoryName))
                    {
                        var categoryKey = CatalogImportAnalyzer.NormalizeKey(row.CategoryName);
                        if (!string.IsNullOrEmpty(categoryKey) && !categoryIdMap.ContainsKey(categoryKey))
                        {
                            var createCat = Category.Create(row.CategoryName.Trim(), null, utcNow);
                            if (createCat.IsSuccess)
                            {
                                db.Categories.Add(createCat.Value);
                                categoryIdMap[categoryKey] = createCat.Value.Id;
                                createdCategoriesCount++;
                                createdLookups = true;
                            }
                        }
                    }
                }

                if (createdLookups)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    db.ChangeTracker.Clear();
                }

                var createdCount = 0;
                var updatedCount = 0;
                var skippedExistingCount = 0;
                var skippedInvalidCount = 0;

                for (var offset = 0; offset < totalRows; offset += BatchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var count = Math.Min(BatchSize, totalRows - offset);
                    Dictionary<Guid, Product> chunkProductsById = [];

                    if (request.Mode == DuplicateBarcodeMode.UpdateExisting)
                    {
                        var chunkIds = new HashSet<Guid>();
                        for (var i = 0; i < count; i++)
                        {
                            var barcode = CatalogImportAnalyzer.NormalizeBarcode(request.Rows[offset + i].Barcode);
                            if (barcode is not null && existingBarcodeToId.TryGetValue(barcode, out var existingId))
                            {
                                chunkIds.Add(existingId);
                            }
                        }

                        if (chunkIds.Count > 0)
                        {
                            var loaded = await db.Products
                                .Where(p => chunkIds.Contains(p.Id))
                                .ToListAsync(cancellationToken);
                            chunkProductsById = loaded.ToDictionary(p => p.Id);
                        }
                    }

                    var chunkUpdated = false;
                    var chunkAdded = false;

                    for (var i = 0; i < count; i++)
                    {
                        var row = request.Rows[offset + i];
                        var cleanBarcode = CatalogImportAnalyzer.NormalizeBarcode(row.Barcode);
                        var cleanName = row.Name?.Trim() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(cleanName))
                        {
                            skippedInvalidCount++;
                            continue;
                        }

                        decimal? parsedStock = null;
                        if (row.CurrentStock.HasValue)
                        {
                            parsedStock = request.ClampNegativeStockToZero && row.CurrentStock.Value < 0m
                                ? 0m
                                : row.CurrentStock.Value;
                        }

                        decimal? parsedSalePrice = row.SalePrice is >= 0m ? row.SalePrice.Value : null;
                        decimal? purchasePrice = row.PurchasePrice is >= 0m ? row.PurchasePrice : null;
                        decimal? minStock = row.MinStock is >= 0m ? row.MinStock : null;
                        decimal? taxRate = row.TaxRate is >= 0m and <= 100m ? row.TaxRate : null;
                        var hasValidWholesale = row.WholesaleMinQuantity is > 0m && row.WholesalePrice is >= 0m;
                        decimal? wholesaleMinQty = hasValidWholesale ? row.WholesaleMinQuantity : null;
                        decimal? wholesalePrice = hasValidWholesale ? row.WholesalePrice : null;

                        var existingProductId = Guid.Empty;
                        var hasExisting = cleanBarcode is not null &&
                                          existingBarcodeToId.TryGetValue(cleanBarcode, out existingProductId);

                        if (hasExisting && request.Mode == DuplicateBarcodeMode.SkipExisting)
                        {
                            skippedExistingCount++;
                            continue;
                        }

                        Guid? supplierId = null;
                        if (!string.IsNullOrWhiteSpace(row.SupplierName))
                        {
                            var supplierKey = CatalogImportAnalyzer.NormalizeKey(row.SupplierName);
                            if (!string.IsNullOrEmpty(supplierKey) &&
                                supplierIdMap.TryGetValue(supplierKey, out var resolvedSupplierId))
                            {
                                supplierId = resolvedSupplierId;
                            }
                        }

                        Guid? categoryId = null;
                        if (!string.IsNullOrWhiteSpace(row.CategoryName))
                        {
                            var categoryKey = CatalogImportAnalyzer.NormalizeKey(row.CategoryName);
                            if (!string.IsNullOrEmpty(categoryKey) &&
                                categoryIdMap.TryGetValue(categoryKey, out var resolvedCategoryId))
                            {
                                categoryId = resolvedCategoryId;
                            }
                        }

                        Guid? resolvedUnitId = null;
                        if (!string.IsNullOrWhiteSpace(row.UnitNameOrSymbol))
                        {
                            var unitKey = CatalogImportAnalyzer.NormalizeKey(row.UnitNameOrSymbol);
                            if (unitMap.TryGetValue(unitKey, out var foundUnitId))
                            {
                                resolvedUnitId = foundUnitId;
                            }
                        }

                        if (hasExisting && chunkProductsById.TryGetValue(existingProductId, out var existing))
                        {
                            var updateData = new ProductData(
                                Name: cleanName,
                                Description: row.Description ?? existing.Description,
                                LocationReference: row.LocationReference ?? existing.LocationReference,
                                Barcode: cleanBarcode,
                                CurrentStock: parsedStock ?? existing.CurrentStock,
                                MinStock: minStock ?? existing.MinStock,
                                MaxStock: existing.MaxStock,
                                UnitOfMeasureId: resolvedUnitId ?? existing.UnitOfMeasureId,
                                CategoryId: categoryId ?? existing.CategoryId,
                                SupplierId: supplierId ?? existing.SupplierId,
                                PurchasePrice: purchasePrice ?? existing.PurchasePrice,
                                SalePrice: parsedSalePrice ?? existing.SalePrice,
                                WholesaleMinQuantity: hasValidWholesale ? wholesaleMinQty : existing.WholesaleMinQuantity,
                                WholesalePrice: hasValidWholesale ? wholesalePrice : existing.WholesalePrice,
                                TaxRate: taxRate ?? existing.TaxRate,
                                ImagePath: existing.ImagePath);

                            var updateResult = existing.Update(updateData, utcNow);
                            if (updateResult.IsFailure)
                            {
                                skippedInvalidCount++;
                                continue;
                            }

                            chunkUpdated = true;
                            updatedCount++;
                        }
                        else
                        {
                            var createData = new ProductData(
                                Name: cleanName,
                                Description: row.Description,
                                LocationReference: row.LocationReference,
                                Barcode: cleanBarcode,
                                CurrentStock: parsedStock ?? 0m,
                                MinStock: minStock,
                                MaxStock: null,
                                UnitOfMeasureId: resolvedUnitId ?? defaultUnitId,
                                CategoryId: categoryId,
                                SupplierId: supplierId,
                                PurchasePrice: purchasePrice,
                                SalePrice: parsedSalePrice ?? 0m,
                                WholesaleMinQuantity: wholesaleMinQty,
                                WholesalePrice: wholesalePrice,
                                TaxRate: taxRate,
                                ImagePath: null);

                            var createResult = Product.Create(createData, utcNow);
                            if (createResult.IsFailure)
                            {
                                skippedInvalidCount++;
                                continue;
                            }

                            var entity = createResult.Value;
                            db.Products.Add(entity);
                            chunkAdded = true;

                            if (cleanBarcode is not null)
                            {
                                existingBarcodeToId[cleanBarcode] = entity.Id;
                                if (request.Mode == DuplicateBarcodeMode.UpdateExisting)
                                {
                                    chunkProductsById[entity.Id] = entity;
                                }
                            }

                            createdCount++;
                        }
                    }

                    if (chunkUpdated)
                    {
                        db.ChangeTracker.DetectChanges();
                    }

                    if (chunkAdded || chunkUpdated)
                    {
                        await db.SaveChangesAsync(cancellationToken);
                        db.ChangeTracker.Clear();
                    }

                    var processed = offset + count;
                    progress?.Report(new CatalogImportProgress(
                        $"Guardando productos ({processed:N0} / {totalRows:N0})...",
                        processed,
                        totalRows));
                }

                await transaction.CommitAsync(cancellationToken);

                return Result.Success(new ImportProductsSummaryDto(
                    CreatedCount: createdCount,
                    UpdatedCount: updatedCount,
                    SkippedExistingCount: skippedExistingCount,
                    SkippedInvalidCount: skippedInvalidCount,
                    CreatedSuppliersCount: createdSuppliersCount,
                    CreatedCategoriesCount: createdCategoriesCount));
            }
            finally
            {
                db.ChangeTracker.AutoDetectChangesEnabled = previousAutoDetect;
            }
        }, cancellationToken);
    }
}
