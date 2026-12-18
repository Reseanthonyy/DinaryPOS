using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class BusinessIntelligenceRepository : IBusinessIntelligenceRepository
{
    private static readonly (int IsoDay, string Label, string ShortLabel)[] WeekdayDefinitions =
    [
        (1, "Lunes", "Lun"),
        (2, "Martes", "Mar"),
        (3, "Miércoles", "Mié"),
        (4, "Jueves", "Jue"),
        (5, "Viernes", "Vie"),
        (6, "Sábado", "Sáb"),
        (7, "Domingo", "Dom"),
    ];

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public BusinessIntelligenceRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<SmartRestockResultDto> GetSmartRestockAsync(
        SmartRestockFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var coverageDays = Math.Max(1, filter.CoverageDays);
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var fromUtc = ToUtc(todayDate.AddDays(-29), offset);
        var toUtc = ToUtc(todayDate.AddDays(1), offset);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var products = await LoadFilteredActiveProductsAsync(
            db,
            filter.SupplierId,
            filter.OnlyWithoutSupplier,
            filter.CategoryId,
            filter.OnlyWithoutCategory,
            cancellationToken);

        if (products.Count == 0)
        {
            return new SmartRestockResultDto([], 0, 0, 0, 0, 0m);
        }

        var salesByProduct = await AggregateProductSalesAsync(
            db,
            filter.SupplierId,
            filter.OnlyWithoutSupplier,
            filter.CategoryId,
            filter.OnlyWithoutCategory,
            fromUtc,
            toUtc,
            cancellationToken);

        var search = SearchTextHelper.Normalize(filter.SearchText ?? string.Empty);
        var matchedRows = new List<(SmartRestockRowDto Row, bool IsDesynchronized)>();

        foreach (var p in products)
        {
            salesByProduct.TryGetValue(p.Id, out var sales);
            var soldLast30Days = sales is not null
                ? SalePricingCalculator.RoundQuantity(sales.UnitsSold)
                : 0m;
            if (soldLast30Days <= 0m)
            {
                continue;
            }

            var dailyDemand = Math.Round(soldLast30Days / 30m, 2, MidpointRounding.AwayFromZero);

            var isDesynchronized = p.CurrentStock < 0m;
            var effectiveStock = Math.Max(0m, p.CurrentStock);
            decimal? daysOfCoverage = dailyDemand > 0m
                ? Math.Round(effectiveStock / dailyDemand, 1, MidpointRounding.AwayFromZero)
                : null;

            var isMinStockAlert = p.MinStock is > 0m && p.CurrentStock <= p.MinStock.Value;
            var isLowCoverage = daysOfCoverage.HasValue && daysOfCoverage.Value <= coverageDays;
            var isZeroOrNegative = p.CurrentStock <= 0m;

            if (!isDesynchronized && !isLowCoverage && !isZeroOrNegative && !isMinStockAlert)
            {
                continue;
            }

            if (!MatchesProductSearch(p, search))
            {
                continue;
            }

            var targetStock = Math.Max(dailyDemand * coverageDays, p.MinStock ?? 0m);
            var rawSuggested = Math.Max(0m, targetStock - effectiveStock);
            var suggestedQty = ProductUnitRules.IsBulkSymbol(p.UnitSymbol)
                ? Math.Round(rawSuggested, 2, MidpointRounding.AwayFromZero)
                : Math.Ceiling(rawSuggested);

            decimal? estimatedCost = p.PurchasePrice is > 0m && suggestedQty > 0m
                ? SalePricingCalculator.RoundCurrency(suggestedQty * p.PurchasePrice.Value)
                : null;

            decimal? grossProfit = sales is not null && sales.HasProfit && sales.GrossProfit.HasValue
                ? SalePricingCalculator.RoundCurrency(sales.GrossProfit.Value)
                : null;

            var statusLabel = isDesynchronized
                ? "Revisar conteo"
                : p.CurrentStock == 0m
                    ? "Agotado"
                    : daysOfCoverage is <= 3m
                        ? "Urgente"
                        : "Por resurtir";

            var row = new SmartRestockRowDto(
                ProductId: p.Id,
                Name: p.Name,
                Barcode: p.Barcode,
                UnitSymbol: p.UnitSymbol,
                SupplierName: p.SupplierName,
                CategoryName: p.CategoryName,
                CurrentStock: SalePricingCalculator.RoundQuantity(p.CurrentStock),
                MinStock: p.MinStock.HasValue ? SalePricingCalculator.RoundQuantity(p.MinStock.Value) : null,
                PurchasePrice: p.PurchasePrice,
                SoldLast30Days: soldLast30Days,
                DailyDemand: dailyDemand,
                DaysOfCoverage: daysOfCoverage,
                SuggestedOrderQty: suggestedQty,
                EstimatedOrderCost: estimatedCost,
                GrossProfitLast30Days: grossProfit,
                IsDesynchronized: isDesynchronized,
                IsOutOfStock: p.CurrentStock == 0m,
                StatusLabel: statusLabel);

            matchedRows.Add((row, isDesynchronized));
        }

        var allCount = matchedRows.Count;
        var reviewCount = matchedRows.Count(x => x.IsDesynchronized);
        var restockCount = allCount - reviewCount;

        var filteredByStatus = filter.StatusFilter switch
        {
            SmartRestockStatusFilter.Restock => matchedRows.Where(x => !x.IsDesynchronized).Select(x => x.Row),
            SmartRestockStatusFilter.ReviewCount => matchedRows.Where(x => x.IsDesynchronized).Select(x => x.Row),
            _ => matchedRows.Select(x => x.Row),
        };

        var ordered = filteredByStatus
            .OrderByDescending(r => r.GrossProfitLast30Days ?? 0m)
            .ThenByDescending(r => r.SoldLast30Days)
            .ThenBy(r => r.DaysOfCoverage ?? (r.CurrentStock <= 0m ? 0m : decimal.MaxValue))
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalEstimatedCost = SalePricingCalculator.RoundCurrency(
            ordered.Sum(r => r.EstimatedOrderCost ?? 0m));

        var pagedItems = Paginate(ordered, page);
        return new SmartRestockResultDto(
            Items: pagedItems,
            TotalCount: ordered.Count,
            AllCount: allCount,
            RestockCount: restockCount,
            ReviewCount: reviewCount,
            TotalEstimatedCost: totalEstimatedCost);
    }

    public async Task<AbcAnalysisResultDto> GetAbcAnalysisAsync(
        AbcAnalysisFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var fromLocal = ResolvePeriodStartLocal(filter.Period, todayDate);
        DateTimeOffset? fromUtc = fromLocal.HasValue ? ToUtc(fromLocal.Value, offset) : null;
        var toUtc = ToUtc(todayDate.AddDays(1), offset);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var products = await LoadFilteredActiveProductsAsync(
            db,
            filter.SupplierId,
            filter.OnlyWithoutSupplier,
            filter.CategoryId,
            filter.OnlyWithoutCategory,
            cancellationToken);

        if (products.Count == 0)
        {
            return new AbcAnalysisResultDto(
                Items: [],
                TotalCount: 0,
                TotalProductsCount: 0,
                TotalMetricValue: 0m,
                ClassA: new AbcClassSummaryDto(0, 0m, 0m),
                ClassB: new AbcClassSummaryDto(0, 0m, 0m),
                ClassC: new AbcClassSummaryDto(0, 0m, 0m),
                ProductsWithoutCostCount: 0);
        }

        var salesByProduct = await AggregateProductSalesAsync(
            db,
            filter.SupplierId,
            filter.OnlyWithoutSupplier,
            filter.CategoryId,
            filter.OnlyWithoutCategory,
            fromUtc,
            toUtc,
            cancellationToken);

        var scored = new List<(ActiveProductRow Product, ProductSalesAggregate Sales, decimal MetricValue, decimal Subtotal, decimal? Profit)>();
        var productsWithoutCostCount = 0;

        foreach (var p in products)
        {
            if (!salesByProduct.TryGetValue(p.Id, out var sales) || sales.UnitsSold <= 0m)
            {
                continue;
            }

            var subtotal = SalePricingCalculator.RoundCurrency(sales.SalesSubtotal);
            decimal? profit = sales.HasProfit && sales.GrossProfit.HasValue
                ? SalePricingCalculator.RoundCurrency(sales.GrossProfit.Value)
                : null;

            if (!profit.HasValue)
            {
                productsWithoutCostCount++;
            }

            var metricValue = filter.Metric == AbcMetric.GrossProfit
                ? Math.Max(0m, profit ?? 0m)
                : Math.Max(0m, subtotal);

            scored.Add((p, sales, metricValue, subtotal, profit));
        }

        var orderedScored = scored
            .OrderByDescending(x => x.MetricValue > 0m)
            .ThenByDescending(x => x.MetricValue)
            .ThenByDescending(x => x.Subtotal)
            .ThenByDescending(x => x.Sales.UnitsSold)
            .ThenBy(x => x.Product.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalPositiveMetric = orderedScored.Sum(x => x.MetricValue);
        var classifiedRows = new List<AbcProductRowDto>(orderedScored.Count);

        var classACount = 0;
        var classATotal = 0m;
        var classBCount = 0;
        var classBTotal = 0m;
        var classCCount = 0;
        var classCTotal = 0m;

        var runningMetric = 0m;
        foreach (var item in orderedScored)
        {
            var prevPct = totalPositiveMetric > 0m
                ? (runningMetric / totalPositiveMetric) * 100m
                : 100m;

            runningMetric += item.MetricValue;

            var abcClass = item.MetricValue <= 0m
                ? "C"
                : prevPct < 80m
                    ? "A"
                    : prevPct < 95m
                        ? "B"
                        : "C";

            var sharePercent = totalPositiveMetric > 0m
                ? Math.Round((item.MetricValue / totalPositiveMetric) * 100m, 1, MidpointRounding.AwayFromZero)
                : 0m;

            var cumulativePercent = totalPositiveMetric > 0m
                ? Math.Min(100m, Math.Round((runningMetric / totalPositiveMetric) * 100m, 1, MidpointRounding.AwayFromZero))
                : 100m;

            switch (abcClass)
            {
                case "A":
                    classACount++;
                    classATotal += item.MetricValue;
                    break;
                case "B":
                    classBCount++;
                    classBTotal += item.MetricValue;
                    break;
                default:
                    classCCount++;
                    classCTotal += item.MetricValue;
                    break;
            }

            classifiedRows.Add(new AbcProductRowDto(
                ProductId: item.Product.Id,
                Name: item.Product.Name,
                Barcode: item.Product.Barcode,
                UnitSymbol: item.Product.UnitSymbol,
                SupplierName: item.Product.SupplierName,
                CategoryName: item.Product.CategoryName,
                UnitsSold: SalePricingCalculator.RoundQuantity(item.Sales.UnitsSold),
                SalesSubtotal: item.Subtotal,
                GrossProfit: item.Profit,
                CurrentStock: SalePricingCalculator.RoundQuantity(item.Product.CurrentStock),
                SharePercent: sharePercent,
                CumulativePercent: cumulativePercent,
                AbcClass: abcClass));
        }

        var search = SearchTextHelper.Normalize(filter.SearchText ?? string.Empty);
        var visible = classifiedRows
            .Where(r => filter.ClassFilter switch
            {
                AbcClassFilter.A => r.AbcClass == "A",
                AbcClassFilter.B => r.AbcClass == "B",
                AbcClassFilter.C => r.AbcClass == "C",
                _ => true,
            })
            .Where(r => string.IsNullOrEmpty(search) ||
                SearchTextHelper.Matches(r.Name, search) ||
                SearchTextHelper.Matches(r.Barcode, search) ||
                SearchTextHelper.Matches(r.SupplierName, search) ||
                SearchTextHelper.Matches(r.CategoryName, search))
            .ToList();

        var pagedItems = Paginate(visible, page);

        return new AbcAnalysisResultDto(
            Items: pagedItems,
            TotalCount: visible.Count,
            TotalProductsCount: classifiedRows.Count,
            TotalMetricValue: SalePricingCalculator.RoundCurrency(totalPositiveMetric),
            ClassA: BuildClassSummary(classACount, classATotal, totalPositiveMetric),
            ClassB: BuildClassSummary(classBCount, classBTotal, totalPositiveMetric),
            ClassC: BuildClassSummary(classCCount, classCTotal, totalPositiveMetric),
            ProductsWithoutCostCount: productsWithoutCostCount);
    }

    public async Task<DeadStockResultDto> GetDeadStockAsync(
        DeadStockFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var days = Math.Max(1, filter.InactivityDays);
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var windowFromUtc = ToUtc(todayDate.AddDays(-(days - 1)), offset);
        var toUtc = ToUtc(todayDate.AddDays(1), offset);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var products = await LoadFilteredActiveProductsAsync(
            db,
            filter.SupplierId,
            filter.OnlyWithoutSupplier,
            filter.CategoryId,
            filter.OnlyWithoutCategory,
            cancellationToken);

        var stockCandidates = products
            .Where(p => p.CurrentStock > 0m && p.CreatedAtUtc.ToUniversalTime() <= windowFromUtc)
            .ToList();

        if (stockCandidates.Count == 0)
        {
            return new DeadStockResultDto([], 0, 0m, 0m, 0);
        }

        var soldWithoutReturns = await (
            from i in db.SaleItems.AsNoTracking()
            join s in db.Sales.AsNoTracking() on i.SaleId equals s.Id
            where s.Status == SaleStatus.Completed
                  && s.SoldAtUtc >= windowFromUtc
                  && s.SoldAtUtc < toUtc
                  && i.ReturnedQuantity == 0m
            select i.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var returnedRows = await (
            from i in db.SaleItems.AsNoTracking()
            join s in db.Sales.AsNoTracking() on i.SaleId equals s.Id
            where s.Status == SaleStatus.Completed
                  && s.SoldAtUtc >= windowFromUtc
                  && s.SoldAtUtc < toUtc
                  && i.ReturnedQuantity != 0m
            select new
            {
                i.ProductId,
                i.Quantity,
                i.ReturnedQuantity,
            })
            .ToListAsync(cancellationToken);

        var activeSoldProductIds = soldWithoutReturns.ToHashSet();
        foreach (var r in returnedRows)
        {
            if (r.Quantity - r.ReturnedQuantity > 0m)
            {
                activeSoldProductIds.Add(r.ProductId);
            }
        }

        var search = SearchTextHelper.Normalize(filter.SearchText ?? string.Empty);
        var deadCandidates = stockCandidates
            .Where(p => !activeSoldProductIds.Contains(p.Id))
            .Where(p => MatchesProductSearch(p, search))
            .ToList();

        if (deadCandidates.Count == 0)
        {
            return new DeadStockResultDto([], 0, 0m, 0m, 0);
        }

        var lastSaleByProduct = new Dictionary<Guid, DateTimeOffset>();
        foreach (var chunk in deadCandidates.Select(p => p.Id).Chunk(500))
        {
            var historicalItems = await (
                from i in db.SaleItems.AsNoTracking()
                join s in db.Sales.AsNoTracking() on i.SaleId equals s.Id
                where chunk.Contains(i.ProductId)
                      && s.Status == SaleStatus.Completed
                      && s.SoldAtUtc < windowFromUtc
                select new
                {
                    i.ProductId,
                    i.Quantity,
                    i.ReturnedQuantity,
                    s.SoldAtUtc,
                })
                .ToListAsync(cancellationToken);

            foreach (var saleItem in historicalItems)
            {
                if (saleItem.Quantity - saleItem.ReturnedQuantity <= 0m)
                {
                    continue;
                }

                if (!lastSaleByProduct.TryGetValue(saleItem.ProductId, out var existing) ||
                    saleItem.SoldAtUtc > existing)
                {
                    lastSaleByProduct[saleItem.ProductId] = saleItem.SoldAtUtc;
                }
            }
        }

        var rows = new List<DeadStockRowDto>(deadCandidates.Count);
        var totalTrappedCapital = 0m;
        var totalUnits = 0m;
        var productsWithoutCostCount = 0;

        foreach (var p in deadCandidates)
        {
            var stock = SalePricingCalculator.RoundQuantity(p.CurrentStock);
            var hasCost = p.PurchasePrice is > 0m;
            var trappedCapital = hasCost
                ? SalePricingCalculator.RoundCurrency(stock * p.PurchasePrice!.Value)
                : 0m;

            if (!hasCost)
            {
                productsWithoutCostCount++;
            }

            totalTrappedCapital += trappedCapital;
            totalUnits += stock;

            DateTimeOffset? lastSaleAtUtc = lastSaleByProduct.TryGetValue(p.Id, out var lastSale)
                ? lastSale
                : null;
            int? daysSinceLastSale = lastSaleAtUtc.HasValue
                ? Math.Max(0, (todayDate - lastSaleAtUtc.Value.ToUniversalTime().ToOffset(offset).Date).Days)
                : null;

            rows.Add(new DeadStockRowDto(
                ProductId: p.Id,
                Name: p.Name,
                Barcode: p.Barcode,
                UnitSymbol: p.UnitSymbol,
                SupplierName: p.SupplierName,
                CategoryName: p.CategoryName,
                CurrentStock: stock,
                PurchasePrice: p.PurchasePrice,
                SalePrice: p.SalePrice,
                TrappedCapital: trappedCapital,
                CreatedAtUtc: p.CreatedAtUtc,
                LastSaleAtUtc: lastSaleAtUtc,
                DaysSinceLastSale: daysSinceLastSale));
        }

        var ordered = rows
            .OrderByDescending(r => r.TrappedCapital)
            .ThenByDescending(r => r.CurrentStock)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pagedItems = Paginate(ordered, page);

        return new DeadStockResultDto(
            Items: pagedItems,
            TotalCount: ordered.Count,
            TotalTrappedCapital: SalePricingCalculator.RoundCurrency(totalTrappedCapital),
            TotalUnits: SalePricingCalculator.RoundQuantity(totalUnits),
            ProductsWithoutCostCount: productsWithoutCostCount);
    }

    public async Task<SalesPatternsDto> GetSalesPatternsAsync(
        BiPeriod period,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var fromLocal = ResolvePeriodStartLocal(period, todayDate);
        DateTimeOffset? fromUtc = fromLocal.HasValue ? ToUtc(fromLocal.Value, offset) : null;
        var toUtc = ToUtc(todayDate.AddDays(1), offset);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAtUtc < toUtc);

        if (fromUtc.HasValue)
        {
            query = query.Where(s => s.SoldAtUtc >= fromUtc.Value);
        }

        var rawSales = await query
            .Select(s => new
            {
                s.SoldAtUtc,
                s.Total,
            })
            .ToListAsync(cancellationToken);

        var weekdayTotals = new decimal[8];
        var weekdayTickets = new int[8];
        var hourTotals = new decimal[24];
        var hourTickets = new int[24];

        var totalSales = 0m;
        var totalTickets = rawSales.Count;
        var minHour = 7;
        var maxHour = 21;

        foreach (var sale in rawSales)
        {
            var localDt = sale.SoldAtUtc.ToUniversalTime().ToOffset(offset).DateTime;
            var isoDay = localDt.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)localDt.DayOfWeek;
            var hour = localDt.Hour;

            weekdayTotals[isoDay] += sale.Total;
            weekdayTickets[isoDay]++;

            hourTotals[hour] += sale.Total;
            hourTickets[hour]++;

            totalSales += sale.Total;

            if (hour < minHour)
            {
                minHour = hour;
            }

            if (hour > maxHour)
            {
                maxHour = hour;
            }
        }

        totalSales = SalePricingCalculator.RoundCurrency(totalSales);
        var averageTicket = totalTickets > 0
            ? SalePricingCalculator.RoundCurrency(totalSales / totalTickets)
            : 0m;

        var byWeekday = new List<SalesPatternWeekdayPointDto>(WeekdayDefinitions.Length);
        SalesPatternWeekdayPointDto? busiestDay = null;

        foreach (var (isoDay, label, shortLabel) in WeekdayDefinitions)
        {
            var dayTotal = SalePricingCalculator.RoundCurrency(weekdayTotals[isoDay]);
            var dayCount = weekdayTickets[isoDay];
            var dayAvg = dayCount > 0
                ? SalePricingCalculator.RoundCurrency(dayTotal / dayCount)
                : 0m;

            var point = new SalesPatternWeekdayPointDto(isoDay, label, shortLabel, dayTotal, dayCount, dayAvg);
            byWeekday.Add(point);

            if (dayCount > 0 && (busiestDay is null || dayTotal > busiestDay.SalesTotal))
            {
                busiestDay = point;
            }
        }

        var byHour = new List<SalesPatternHourPointDto>(maxHour - minHour + 1);
        SalesPatternHourPointDto? peakHour = null;

        for (var h = minHour; h <= maxHour; h++)
        {
            var hTotal = SalePricingCalculator.RoundCurrency(hourTotals[h]);
            var hCount = hourTickets[h];
            var hAvg = hCount > 0
                ? SalePricingCalculator.RoundCurrency(hTotal / hCount)
                : 0m;

            var point = new SalesPatternHourPointDto(
                Hour: h,
                Label: $"{h:00}h",
                RangeLabel: $"{h:00}:00–{h:00}:59",
                SalesTotal: hTotal,
                TicketsCount: hCount,
                AverageTicket: hAvg);

            byHour.Add(point);

            if (hCount > 0 && (peakHour is null || hTotal > peakHour.SalesTotal))
            {
                peakHour = point;
            }
        }

        var periodLabel = period switch
        {
            BiPeriod.Last30Days => "Últimos 30 días",
            BiPeriod.Last90Days => "Últimos 90 días",
            BiPeriod.ThisYear => $"Este año ({todayDate.Year})",
            _ => "Todo el historial",
        };

        return new SalesPatternsDto(
            Period: period,
            PeriodLabel: periodLabel,
            TotalSales: totalSales,
            TotalTickets: totalTickets,
            AverageTicket: averageTicket,
            BusiestDayLabel: busiestDay?.Label,
            BusiestDaySales: busiestDay?.SalesTotal ?? 0m,
            BusiestDayTickets: busiestDay?.TicketsCount ?? 0,
            PeakHourLabel: peakHour?.RangeLabel,
            PeakHourSales: peakHour?.SalesTotal ?? 0m,
            PeakHourTickets: peakHour?.TicketsCount ?? 0,
            ByWeekday: byWeekday,
            ByHour: byHour);
    }

    private static IQueryable<Product> FilterActiveProducts(
        DinaryPosDbContext db,
        Guid? supplierId,
        bool onlyWithoutSupplier,
        Guid? categoryId,
        bool onlyWithoutCategory)
    {
        var query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive);

        if (onlyWithoutSupplier)
        {
            query = query.Where(p => p.SupplierId == null);
        }
        else if (supplierId.HasValue)
        {
            query = query.Where(p => p.SupplierId == supplierId.Value);
        }

        if (onlyWithoutCategory)
        {
            query = query.Where(p => p.CategoryId == null);
        }
        else if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        return query;
    }

    private static Task<List<ActiveProductRow>> LoadFilteredActiveProductsAsync(
        DinaryPosDbContext db,
        Guid? supplierId,
        bool onlyWithoutSupplier,
        Guid? categoryId,
        bool onlyWithoutCategory,
        CancellationToken cancellationToken)
        => FilterActiveProducts(db, supplierId, onlyWithoutSupplier, categoryId, onlyWithoutCategory)
            .Select(p => new ActiveProductRow(
                p.Id,
                p.Name,
                p.Barcode,
                p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
                p.Supplier != null ? p.Supplier.Name : null,
                p.Category != null ? p.Category.Name : null,
                p.CurrentStock,
                p.MinStock,
                p.PurchasePrice,
                p.SalePrice,
                p.CreatedAtUtc))
            .ToListAsync(cancellationToken);

    private static async Task<Dictionary<Guid, ProductSalesAggregate>> AggregateProductSalesAsync(
        DinaryPosDbContext db,
        Guid? supplierId,
        bool onlyWithoutSupplier,
        Guid? categoryId,
        bool onlyWithoutCategory,
        DateTimeOffset? fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, ProductSalesAggregate>();

        var filteredProducts = FilterActiveProducts(
            db,
            supplierId,
            onlyWithoutSupplier,
            categoryId,
            onlyWithoutCategory);

        var salesQuery = db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAtUtc < toUtc);

        if (fromUtc.HasValue)
        {
            salesQuery = salesQuery.Where(s => s.SoldAtUtc >= fromUtc.Value);
        }

        var rawItems = await (
            from i in db.SaleItems.AsNoTracking()
            join s in salesQuery on i.SaleId equals s.Id
            join p in filteredProducts on i.ProductId equals p.Id
            select new
            {
                i.ProductId,
                i.Quantity,
                i.ReturnedQuantity,
                i.UnitPrice,
                i.DiscountPercent,
                i.TaxRate,
                i.Subtotal,
                i.PurchasePriceSnapshot,
                i.Profit,
            })
            .ToListAsync(cancellationToken);

        foreach (var item in rawItems)
        {
            var activeQty = Math.Max(0m, item.Quantity - item.ReturnedQuantity);
            if (activeQty <= 0m)
            {
                continue;
            }

            var lineSubtotal = item.ReturnedQuantity > 0m
                ? SalePricingCalculator.CalculateLine(activeQty, item.UnitPrice, item.DiscountPercent, item.TaxRate).Subtotal
                : item.Subtotal;

            decimal? lineProfit = null;
            if (item.PurchasePriceSnapshot is > 0m)
            {
                var lineCost = SalePricingCalculator.RoundCurrency(item.PurchasePriceSnapshot.Value * activeQty);
                lineProfit = item.ReturnedQuantity > 0m || !item.Profit.HasValue
                    ? SalePricingCalculator.RoundCurrency(lineSubtotal - lineCost)
                    : item.Profit.Value;
            }

            if (!result.TryGetValue(item.ProductId, out var acc))
            {
                acc = new ProductSalesAggregate();
                result[item.ProductId] = acc;
            }

            acc.UnitsSold += activeQty;
            acc.SalesSubtotal += lineSubtotal;
            if (lineProfit.HasValue)
            {
                acc.GrossProfit = (acc.GrossProfit ?? 0m) + lineProfit.Value;
                acc.HasProfit = true;
            }
        }

        return result;
    }

    private static DateTime? ResolvePeriodStartLocal(BiPeriod period, DateTime todayDate) => period switch
    {
        BiPeriod.Last30Days => todayDate.AddDays(-29),
        BiPeriod.Last90Days => todayDate.AddDays(-89),
        BiPeriod.ThisYear => new DateTime(todayDate.Year, 1, 1),
        BiPeriod.AllTime => null,
        _ => todayDate.AddDays(-29),
    };

    private static DateTimeOffset ToUtc(DateTime localDate, TimeSpan offset)
        => new DateTimeOffset(DateTime.SpecifyKind(localDate, DateTimeKind.Unspecified), offset).ToUniversalTime();

    private static bool MatchesProductSearch(ActiveProductRow product, string normalizedSearch)
        => string.IsNullOrEmpty(normalizedSearch) ||
           SearchTextHelper.Matches(product.Name, normalizedSearch) ||
           SearchTextHelper.Matches(product.Barcode, normalizedSearch) ||
           SearchTextHelper.Matches(product.SupplierName, normalizedSearch) ||
           SearchTextHelper.Matches(product.CategoryName, normalizedSearch);

    private static AbcClassSummaryDto BuildClassSummary(int count, decimal metricTotal, decimal overallPositiveTotal)
    {
        var roundedTotal = SalePricingCalculator.RoundCurrency(metricTotal);
        var sharePercent = overallPositiveTotal > 0m
            ? Math.Round((metricTotal / overallPositiveTotal) * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;
        return new AbcClassSummaryDto(count, sharePercent, roundedTotal);
    }

    private static IReadOnlyList<T> Paginate<T>(IReadOnlyList<T> items, PageRequest page)
    {
        var size = page.NormalizedPageSize;
        if (!size.HasValue)
        {
            return items;
        }

        var pageNumber = page.NormalizedPageNumber;
        var skip = (pageNumber - 1) * size.Value;
        return items.Skip(skip).Take(size.Value).ToList();
    }

    private sealed record ActiveProductRow(
        Guid Id,
        string Name,
        string? Barcode,
        string UnitSymbol,
        string? SupplierName,
        string? CategoryName,
        decimal CurrentStock,
        decimal? MinStock,
        decimal? PurchasePrice,
        decimal SalePrice,
        DateTimeOffset CreatedAtUtc);

    private sealed class ProductSalesAggregate
    {
        public decimal UnitsSold { get; set; }
        public decimal SalesSubtotal { get; set; }
        public decimal? GrossProfit { get; set; }
        public bool HasProfit { get; set; }
    }
}
