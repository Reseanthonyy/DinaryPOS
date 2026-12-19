using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Quotations;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

public sealed class QuotationRepository : IQuotationRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public QuotationRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<Result<SavedQuotationDto>> SaveQuotationAsync(
        SaveQuotationCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.Items is null || command.Items.Count == 0)
        {
            return Result.Failure<SavedQuotationDto>(
                DomainError.Validation("Quotation.EmptyItems", "Agrega al menos un producto para guardar la cotización."));
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var productIds = command.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.UnitOfMeasure)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var drafts = new List<QuotationItemDraft>(command.Items.Count);
        foreach (var item in command.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                return Result.Failure<SavedQuotationDto>(
                    DomainError.NotFound("Quotation.ProductNotFound", "Uno de los productos ya no existe en el catálogo."));
            }

            if (!product.IsActive)
            {
                return Result.Failure<SavedQuotationDto>(
                    DomainError.Conflict(
                        "Quotation.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede incluirse en la cotización."));
            }

            decimal effectivePrice;
            bool appliedWholesale;
            if (item.CustomUnitPrice.HasValue)
            {
                effectivePrice = item.CustomUnitPrice.Value;
                appliedWholesale = false;
            }
            else
            {
                effectivePrice = product.GetEffectiveUnitPrice(item.Quantity);
                appliedWholesale = product.HasWholesale && item.Quantity >= product.WholesaleMinQuantity!.Value;
            }

            drafts.Add(new QuotationItemDraft(
                ProductId: product.Id,
                ProductNameSnapshot: product.Name,
                BarcodeSnapshot: product.Barcode,
                UnitSymbolSnapshot: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: item.Quantity,
                UnitPriceSnapshot: effectivePrice,
                CustomUnitPrice: item.CustomUnitPrice,
                AppliedWholesale: appliedWholesale,
                TaxRate: product.TaxRate,
                DiscountPercent: item.DiscountPercent));
        }

        string? customerNameSnapshot = null;
        if (command.CustomerId.HasValue)
        {
            customerNameSnapshot = await db.Customers
                .AsNoTracking()
                .Where(c => c.Id == command.CustomerId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        Quotation quotation;
        var isUpdate = command.QuotationId.HasValue;

        if (isUpdate)
        {
            var existing = await db.Quotations
                .Include(q => q.Items)
                .FirstOrDefaultAsync(q => q.Id == command.QuotationId!.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<SavedQuotationDto>(
                    DomainError.NotFound("Quotation.NotFound", "La cotización que intentas actualizar ya no existe."));
            }

            if (existing.Status == QuotationStatus.Completed)
            {
                return Result.Failure<SavedQuotationDto>(
                    DomainError.Conflict("Quotation.AlreadyCompleted", "Esta cotización ya fue cobrada y no puede modificarse."));
            }

            db.QuotationItems.RemoveRange(existing.Items);

            var updateResult = existing.Update(
                utcNow: utcNow,
                itemDrafts: drafts,
                customerId: command.CustomerId,
                customerNameSnapshot: customerNameSnapshot,
                notes: command.Notes,
                userId: command.UserId,
                userNameSnapshot: command.UserNameSnapshot);

            if (updateResult.IsFailure)
            {
                return Result.Failure<SavedQuotationDto>(updateResult.Error);
            }

            db.QuotationItems.AddRange(existing.Items);
            quotation = existing;
        }
        else
        {
            var maxFolio = await db.Quotations
                .AsNoTracking()
                .Select(q => (long?)q.Folio)
                .MaxAsync(cancellationToken);
            var nextFolio = (maxFolio ?? 0L) + 1L;

            var createResult = Quotation.Create(
                folio: nextFolio,
                utcNow: utcNow,
                itemDrafts: drafts,
                customerId: command.CustomerId,
                customerNameSnapshot: customerNameSnapshot,
                notes: command.Notes,
                userId: command.UserId,
                userNameSnapshot: command.UserNameSnapshot);

            if (createResult.IsFailure)
            {
                return Result.Failure<SavedQuotationDto>(createResult.Error);
            }

            quotation = createResult.Value;
            db.Quotations.Add(quotation);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedQuotationDto(
            Id: quotation.Id,
            Folio: quotation.Folio,
            FolioDisplay: quotation.FolioDisplay,
            Total: quotation.Total,
            ItemsCount: quotation.Items.Count,
            IsUpdate: isUpdate));
    }

    public async Task<PagedResult<QuotationListItemDto>> GetQuotationsPageAsync(
        QuotationStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageRequest);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Quotations
            .AsNoTracking()
            .Where(q => q.Status == status);

        if (status == QuotationStatus.Completed)
        {
            if (fromUtc.HasValue)
            {
                query = query.Where(q => q.CompletedAtUtc >= fromUtc.Value);
            }

            if (toUtc.HasValue)
            {
                query = query.Where(q => q.CompletedAtUtc <= toUtc.Value);
            }

            query = query
                .OrderByDescending(q => q.CompletedAtUtc)
                .ThenByDescending(q => q.Folio);
        }
        else
        {
            query = query
                .OrderByDescending(q => q.UpdatedAtUtc)
                .ThenByDescending(q => q.Folio);
        }

        var rows = await query
            .Select(q => new QuotationListItemDto(
                q.Id,
                q.Folio,
                string.Empty,
                q.Status,
                q.CreatedAtUtc,
                q.UpdatedAtUtc,
                q.CompletedAtUtc,
                q.CustomerNameSnapshot,
                q.UserNameSnapshot,
                q.Items.Count,
                q.Total,
                q.ConvertedSaleId,
                q.ConvertedSaleFolioSnapshot))
            .ToListAsync(cancellationToken);

        // Format FolioDisplay consistently in memory
        var normalizedRows = rows
            .Select(r => r with { FolioDisplay = $"#COT{r.Folio:D4}" })
            .ToList();

        var term = SearchTextHelper.Normalize(searchText ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(term))
        {
            normalizedRows = normalizedRows
                .Where(r =>
                    SearchTextHelper.Matches(r.FolioDisplay, term) ||
                    SearchTextHelper.Matches(r.Folio.ToString(System.Globalization.CultureInfo.InvariantCulture), term) ||
                    SearchTextHelper.Matches(r.CustomerName, term) ||
                    SearchTextHelper.Matches(r.UserName, term) ||
                    SearchTextHelper.Matches(r.ConvertedSaleFolio, term))
                .ToList();
        }

        var totalCount = normalizedRows.Count;
        var pageSize = pageRequest.PageSize;
        var effectivePageSize = pageSize is > 0 ? pageSize.Value : Math.Max(1, totalCount);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)effectivePageSize));
        var safePage = Math.Clamp(pageRequest.PageNumber, 1, totalPages);

        var pageItems = pageSize is > 0
            ? normalizedRows
                .Skip((safePage - 1) * pageSize.Value)
                .Take(pageSize.Value)
                .ToList()
            : normalizedRows;

        return new PagedResult<QuotationListItemDto>(pageItems, totalCount, safePage, pageSize);
    }

    public async Task<QuotationDetailDto?> GetQuotationDetailAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var quotation = await db.Quotations
            .AsNoTracking()
            .Include(q => q.Items)
            .FirstOrDefaultAsync(q => q.Id == quotationId, cancellationToken);

        if (quotation is null)
        {
            return null;
        }

        var items = quotation.Items
            .OrderBy(i => i.ProductNameSnapshot, StringComparer.OrdinalIgnoreCase)
            .Select(i => new QuotationDetailItemDto(
                i.Id,
                i.ProductId,
                i.ProductNameSnapshot,
                i.BarcodeSnapshot,
                i.UnitSymbolSnapshot,
                i.Quantity,
                i.UnitPriceSnapshot,
                i.CustomUnitPrice,
                i.AppliedWholesale,
                i.DiscountPercent,
                i.DiscountAmount,
                i.TaxRate,
                i.Subtotal,
                i.TaxAmount,
                i.LineTotal))
            .ToList();

        return new QuotationDetailDto(
            Id: quotation.Id,
            Folio: quotation.Folio,
            FolioDisplay: quotation.FolioDisplay,
            Status: quotation.Status,
            CreatedAtUtc: quotation.CreatedAtUtc,
            UpdatedAtUtc: quotation.UpdatedAtUtc,
            CompletedAtUtc: quotation.CompletedAtUtc,
            CustomerId: quotation.CustomerId,
            CustomerName: quotation.CustomerNameSnapshot,
            UserName: quotation.UserNameSnapshot,
            Notes: quotation.Notes,
            Subtotal: quotation.Subtotal,
            DiscountTotal: quotation.DiscountTotal,
            TaxTotal: quotation.TaxTotal,
            Total: quotation.Total,
            ConvertedSaleId: quotation.ConvertedSaleId,
            ConvertedSaleFolio: quotation.ConvertedSaleFolioSnapshot,
            Items: items);
    }

    public async Task<QuotationForPosDto?> GetQuotationForPosAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var quotation = await db.Quotations
            .AsNoTracking()
            .Include(q => q.Items)
            .FirstOrDefaultAsync(q => q.Id == quotationId && q.Status == QuotationStatus.Pending, cancellationToken);

        if (quotation is null)
        {
            return null;
        }

        var productIds = quotation.Items.Select(i => i.ProductId).Distinct().ToList();
        var liveProducts = await db.Products
            .AsNoTracking()
            .Include(p => p.UnitOfMeasure)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var activeLines = new List<QuotationForPosLineDto>();
        var inactiveNames = new List<string>();

        foreach (var item in quotation.Items)
        {
            if (!liveProducts.TryGetValue(item.ProductId, out var product) || !product.IsActive)
            {
                inactiveNames.Add(item.ProductNameSnapshot);
                continue;
            }

            var posProduct = new PosProductDto(
                product.Id,
                product.Name,
                product.Barcode,
                product.UnitOfMeasure?.Symbol ?? "pz",
                product.CurrentStock,
                product.SalePrice,
                product.WholesaleMinQuantity,
                product.WholesalePrice,
                product.TaxRate,
                product.ImagePath,
                null);

            activeLines.Add(new QuotationForPosLineDto(
                Product: posProduct,
                Quantity: item.Quantity,
                CustomUnitPrice: item.CustomUnitPrice,
                DiscountPercent: item.DiscountPercent));
        }

        CustomerLookupDto? customer = null;
        if (quotation.CustomerId.HasValue)
        {
            customer = await db.Customers
                .AsNoTracking()
                .Where(c => c.Id == quotation.CustomerId.Value && c.IsActive)
                .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new QuotationForPosDto(
            Id: quotation.Id,
            Folio: quotation.Folio,
            FolioDisplay: quotation.FolioDisplay,
            SavedTotal: quotation.Total,
            Customer: customer,
            Notes: quotation.Notes,
            ActiveLines: activeLines,
            InactiveProductNames: inactiveNames);
    }

    public async Task<Result> DeletePendingQuotationAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var quotation = await db.Quotations
            .FirstOrDefaultAsync(q => q.Id == quotationId, cancellationToken);

        if (quotation is null)
        {
            return Result.Failure(DomainError.NotFound("Quotation.NotFound", "La cotización ya no existe."));
        }

        if (quotation.Status == QuotationStatus.Completed)
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Quotation.CannotDeleteCompleted",
                    "No se puede eliminar una cotización que ya fue cobrada."));
        }

        db.Quotations.Remove(quotation);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
