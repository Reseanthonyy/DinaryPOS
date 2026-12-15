using System.Globalization;
using System.Linq.Expressions;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class SalesReportRepository : ISalesReportRepository
{
    private const int SqlChunkSize = 500;

    private static readonly Expression<Func<Sale, SaleReportRowDto>> ToReportRow = s =>
        new SaleReportRowDto(
            s.Id,
            s.Folio,
            $"#{s.Folio:D6}",
            s.SoldAtUtc,
            s.CustomerNameSnapshot,
            s.PaymentMethod,
            s.Status,
            s.Subtotal,
            s.TaxTotal,
            s.DiscountTotal,
            s.Total,
            s.RefundedAmount,
            s.TotalProfit,
            s.Items.Count,
            s.Items.Count(i => !i.IsReturned && (i.PurchasePriceSnapshot == null || i.PurchasePriceSnapshot <= 0m)),
            s.Notes,
            s.UserNameSnapshot,
            s.UserId);

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public SalesReportRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record SaleReportSearchCandidate(
        Guid Id,
        long Folio,
        string? CustomerName,
        string? UserName,
        string? Notes,
        SaleStatus Status,
        decimal Subtotal,
        decimal TaxTotal,
        decimal DiscountTotal,
        decimal Total,
        decimal? TotalProfit,
        int ItemsWithoutCostCount);

    public async Task<SalesReportResultDto> GetSalesReportAsync(
        SalesReportFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            IQueryable<Sale> baseQuery = db.Sales.AsNoTracking();

            // Native SQLite range filtering using IX_Sales_SoldAtUtc
            if (filter.FromUtc.HasValue)
            {
                var fromUtc = filter.FromUtc.Value.ToUniversalTime();
                baseQuery = baseQuery.Where(s => s.SoldAtUtc >= fromUtc);
            }

            if (filter.ToUtc.HasValue)
            {
                var toUtc = filter.ToUtc.Value.ToUniversalTime();
                baseQuery = baseQuery.Where(s => s.SoldAtUtc <= toUtc);
            }

            if (filter.UserId.HasValue)
            {
                var userId = filter.UserId.Value;
                baseQuery = baseQuery.Where(s => s.UserId == userId);
            }

            var pageSize = pageRequest?.NormalizedPageSize;
            var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;
            var sortBy = pageRequest?.SortBy;
            var descending = pageRequest?.SortDirection == SortDirection.Descending;

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);

                var candidates = await ApplySort(baseQuery, sortBy, descending)
                    .Select(s => new SaleReportSearchCandidate(
                        s.Id,
                        s.Folio,
                        s.CustomerNameSnapshot,
                        s.UserNameSnapshot,
                        s.Notes,
                        s.Status,
                        s.Subtotal,
                        s.TaxTotal,
                        s.DiscountTotal,
                        s.Total,
                        s.TotalProfit,
                        s.Items.Count(i => !i.IsReturned && (i.PurchasePriceSnapshot == null || i.PurchasePriceSnapshot <= 0m))))
                    .ToListAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var matched = candidates
                    .Where(c => MatchesCandidate(c, term))
                    .ToList();

                var activeMatched = matched.Where(c => c.Status == SaleStatus.Completed).ToList();
                var searchSummary = new SalesReportSummaryDto(
                    ActiveTicketsCount: activeMatched.Count,
                    CancelledTicketsCount: matched.Count - activeMatched.Count,
                    SubtotalTotal: activeMatched.Sum(c => c.Subtotal),
                    TaxTotal: activeMatched.Sum(c => c.TaxTotal),
                    DiscountTotal: activeMatched.Sum(c => c.DiscountTotal),
                    TotalSold: activeMatched.Sum(c => c.Total),
                    TotalProfit: activeMatched.Where(c => c.TotalProfit.HasValue).Sum(c => c.TotalProfit!.Value),
                    ItemsWithoutCostCount: activeMatched.Sum(c => c.ItemsWithoutCostCount));

                var totalMatched = matched.Count;
                var totalMatchedPages = pageSize is > 0
                    ? Math.Max(1, (int)Math.Ceiling(totalMatched / (double)pageSize.Value))
                    : 1;
                var clampedMatchedPage = Math.Clamp(requestedPage, 1, totalMatchedPages);

                IEnumerable<SaleReportSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new SalesReportResultDto([], searchSummary, totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, SaleReportRowDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await db.Sales
                        .AsNoTracking()
                        .Where(s => chunkIds.Contains(s.Id))
                        .Select(ToReportRow)
                        .ToListAsync(cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedRows = new List<SaleReportRowDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedRows.Add(dto);
                    }
                }

                return new SalesReportResultDto(orderedRows, searchSummary, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new SalesReportResultDto(
                    [],
                    new SalesReportSummaryDto(0, 0, 0m, 0m, 0m, 0m, 0m, 0),
                    0,
                    clampedPage,
                    pageSize);
            }

            var activeQuery = baseQuery.Where(s => s.Status == SaleStatus.Completed);
            var activeCount = await activeQuery.CountAsync(cancellationToken);
            SalesReportSummaryDto summary;

            if (activeCount == 0)
            {
                summary = new SalesReportSummaryDto(0, totalCount, 0m, 0m, 0m, 0m, 0m, 0);
            }
            else
            {
                var totals = await activeQuery
                    .GroupBy(_ => 1)
                    .Select(g => new
                    {
                        SubtotalTotal = g.Sum(s => s.Subtotal),
                        TaxTotal = g.Sum(s => s.TaxTotal),
                        DiscountTotal = g.Sum(s => s.DiscountTotal),
                        TotalSold = g.Sum(s => s.Total),
                        TotalProfit = g.Sum(s => s.TotalProfit ?? 0m),
                    })
                    .FirstAsync(cancellationToken);

                var itemsWithoutCostCount = await db.SaleItems
                    .AsNoTracking()
                    .Where(i => !i.IsReturned && (i.PurchasePriceSnapshot == null || i.PurchasePriceSnapshot <= 0m))
                    .Join(activeQuery, i => i.SaleId, s => s.Id, (i, _) => i.Id)
                    .CountAsync(cancellationToken);

                summary = new SalesReportSummaryDto(
                    ActiveTicketsCount: activeCount,
                    CancelledTicketsCount: totalCount - activeCount,
                    SubtotalTotal: totals.SubtotalTotal,
                    TaxTotal: totals.TaxTotal,
                    DiscountTotal: totals.DiscountTotal,
                    TotalSold: totals.TotalSold,
                    TotalProfit: totals.TotalProfit,
                    ItemsWithoutCostCount: itemsWithoutCostCount);
            }

            IQueryable<Sale> pagedQuery = ApplySort(baseQuery, sortBy, descending);
            if (pageSize is > 0)
            {
                pagedQuery = pagedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var rows = await pagedQuery
                .Select(ToReportRow)
                .ToListAsync(cancellationToken);

            return new SalesReportResultDto(rows, summary, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    public async Task<SaleDetailDto?> GetSaleDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return null;
        }

        var items = sale.Items
            .Select(i => new SaleDetailItemDto(
                i.Id,
                i.ProductName,
                i.BarcodeSnapshot,
                i.UnitSymbol,
                i.Quantity,
                i.ReturnedQuantity,
                i.UnitPrice,
                i.DiscountPercent,
                i.DiscountAmount,
                i.TaxRate,
                i.Subtotal,
                i.TaxAmount,
                i.LineTotal,
                i.Profit,
                i.IsReturned))
            .ToList();

        return new SaleDetailDto(
            sale.Id,
            sale.Folio,
            sale.FolioDisplay,
            sale.SoldAtUtc,
            sale.CustomerNameSnapshot,
            sale.PaymentMethod,
            sale.Status,
            sale.Subtotal,
            sale.TaxTotal,
            sale.DiscountTotal,
            sale.Total,
            sale.CashAmount,
            sale.CardAmount,
            sale.TransferAmount,
            sale.ChangeAmount,
            sale.RefundedAmount,
            sale.TotalProfit,
            sale.Notes,
            items,
            sale.UserNameSnapshot);
    }

    public async Task<Result> CancelSaleAsync(
        Guid saleId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var sale = await db.Sales
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return Result.Failure(DomainError.NotFound("Sale.NotFound", "No se encontró el ticket seleccionado."));
        }

        var previousRefunded = sale.RefundedAmount;
        var cancelResult = sale.Cancel(utcNow);
        if (cancelResult.IsFailure)
        {
            return Result.Failure(cancelResult.Error);
        }

        var stockRestores = cancelResult.Value;
        if (stockRestores.Count > 0)
        {
            var productIds = stockRestores.Keys.ToList();
            var trackedProducts = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToListAsync(cancellationToken);

            foreach (var product in trackedProducts)
            {
                if (stockRestores.TryGetValue(product.Id, out var qty))
                {
                    product.AdjustStockBy(qty, utcNow);
                }
            }
        }

        var refundDelta = SalePricingCalculator.RoundCurrency(sale.RefundedAmount - previousRefunded);
        await RecordSaleRefundMovementsAsync(
            db,
            sale,
            previousRefunded,
            refundDelta,
            concept: $"Cancelación ticket {sale.FolioDisplay}",
            utcNow: utcNow,
            userId: userId,
            userNameSnapshot: userNameSnapshot,
            cancellationToken: cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<bool>> ReturnSaleItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var sale = await db.Sales
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return Result.Failure<bool>(DomainError.NotFound("Sale.NotFound", "No se encontró el ticket seleccionado."));
        }

        var previousRefunded = sale.RefundedAmount;
        var returnResult = sale.ReturnItem(saleItemId, utcNow, quantityToReturn);
        if (returnResult.IsFailure)
        {
            return Result.Failure<bool>(returnResult.Error);
        }

        var (productId, qtyRestored, ticketCancelled) = returnResult.Value;
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        product?.AdjustStockBy(qtyRestored, utcNow);

        var refundDelta = SalePricingCalculator.RoundCurrency(sale.RefundedAmount - previousRefunded);
        await RecordSaleRefundMovementsAsync(
            db,
            sale,
            previousRefunded,
            refundDelta,
            concept: $"Devolución ticket {sale.FolioDisplay}",
            utcNow: utcNow,
            userId: userId,
            userNameSnapshot: userNameSnapshot,
            cancellationToken: cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(ticketCancelled);
    }

    private static async Task RecordSaleRefundMovementsAsync(
        DinaryPosDbContext db,
        Sale sale,
        decimal previousRefunded,
        decimal refundDelta,
        string concept,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken)
    {
        if (refundDelta <= 0m || !userId.HasValue)
        {
            return;
        }

        var activeShiftId = await db.CashRegisterShifts
            .AsNoTracking()
            .Where(s => s.Status == CashRegisterShiftStatus.Open && s.UserId == userId.Value)
            .OrderByDescending(s => s.OpenedAtUtc)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (!activeShiftId.HasValue)
        {
            return;
        }

        var netCash = SalePricingCalculator.RoundCurrency(Math.Max(0m, sale.CashAmount - sale.ChangeAmount));
        var remainingPrevious = Math.Max(0m, previousRefunded);

        var prevCash = Math.Min(netCash, remainingPrevious);
        remainingPrevious -= prevCash;
        var availCash = SalePricingCalculator.RoundCurrency(netCash - prevCash);

        var prevCard = Math.Min(sale.CardAmount, remainingPrevious);
        remainingPrevious -= prevCard;
        var availCard = SalePricingCalculator.RoundCurrency(sale.CardAmount - prevCard);

        var prevTransfer = Math.Min(sale.TransferAmount, remainingPrevious);
        var availTransfer = SalePricingCalculator.RoundCurrency(sale.TransferAmount - prevTransfer);

        var remainingToAllocate = refundDelta;

        var refundCash = Math.Min(availCash, remainingToAllocate);
        remainingToAllocate = SalePricingCalculator.RoundCurrency(remainingToAllocate - refundCash);

        var refundCard = Math.Min(availCard, remainingToAllocate);
        remainingToAllocate = SalePricingCalculator.RoundCurrency(remainingToAllocate - refundCard);

        var refundTransfer = Math.Min(availTransfer, remainingToAllocate);
        remainingToAllocate = SalePricingCalculator.RoundCurrency(remainingToAllocate - refundTransfer);

        if (remainingToAllocate > 0m)
        {
            refundCash = SalePricingCalculator.RoundCurrency(refundCash + remainingToAllocate);
        }

        void AddChannelMovement(CashPaymentChannel channel, decimal amount)
        {
            if (amount <= 0m)
            {
                return;
            }

            var created = CashRegisterMovement.CreateSaleRefund(
                shiftId: activeShiftId.Value,
                channel: channel,
                amount: amount,
                saleId: sale.Id,
                saleFolioSnapshot: sale.FolioDisplay,
                concept: concept,
                utcNow: utcNow,
                userId: userId,
                userNameSnapshot: userNameSnapshot);

            if (created.IsSuccess)
            {
                db.CashRegisterMovements.Add(created.Value);
            }
        }

        AddChannelMovement(CashPaymentChannel.Cash, refundCash);
        AddChannelMovement(CashPaymentChannel.Card, refundCard);
        AddChannelMovement(CashPaymentChannel.Transfer, refundTransfer);
    }

    private static IQueryable<Sale> ApplySort(IQueryable<Sale> query, string? sortBy, bool descending)
    {
        var key = sortBy?.Trim().ToLowerInvariant();
        return key switch
        {
            "folio" => descending
                ? query.OrderByDescending(s => s.Folio)
                : query.OrderBy(s => s.Folio),
            "customer" => descending
                ? query.OrderByDescending(s => EF.Functions.Collate(s.CustomerNameSnapshot ?? "Público en general", "NOCASE")).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => EF.Functions.Collate(s.CustomerNameSnapshot ?? "Público en general", "NOCASE")).ThenBy(s => s.Folio),
            "user" => descending
                ? query.OrderByDescending(s => EF.Functions.Collate(s.UserNameSnapshot ?? "—", "NOCASE")).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => EF.Functions.Collate(s.UserNameSnapshot ?? "—", "NOCASE")).ThenBy(s => s.Folio),
            "subtotal" => descending
                ? query.OrderByDescending(s => s.Subtotal).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.Subtotal).ThenBy(s => s.Folio),
            "tax" => descending
                ? query.OrderByDescending(s => s.TaxTotal).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.TaxTotal).ThenBy(s => s.Folio),
            "discount" => descending
                ? query.OrderByDescending(s => s.DiscountTotal).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.DiscountTotal).ThenBy(s => s.Folio),
            "total" => descending
                ? query.OrderByDescending(s => s.Total).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.Total).ThenBy(s => s.Folio),
            _ => descending
                ? query.OrderByDescending(s => s.SoldAtUtc).ThenByDescending(s => s.Folio)
                : query.OrderBy(s => s.SoldAtUtc).ThenBy(s => s.Folio),
        };
    }

    private static bool MatchesCandidate(SaleReportSearchCandidate c, string term)
    {
        var folioDisplay = $"#{c.Folio:D6}";
        return SearchTextHelper.Matches(folioDisplay, term) ||
               SearchTextHelper.Matches(c.Folio.ToString(CultureInfo.InvariantCulture), term) ||
               SearchTextHelper.Matches(c.CustomerName, term) ||
               SearchTextHelper.Matches(c.UserName, term) ||
               SearchTextHelper.Matches(c.Notes, term);
    }
}
