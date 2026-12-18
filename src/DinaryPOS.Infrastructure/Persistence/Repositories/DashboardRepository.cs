using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class DashboardRepository : IDashboardRepository
{
    private static readonly CultureInfo EsMxCulture = CultureInfo.GetCultureInfo("es-MX");

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public DashboardRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(
        DashboardPeriod period,
        DashboardPeriod chartPeriod,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var (fromLocal, toLocalExclusive, prevFromLocal, prevToLocalExclusive, rangeLabel) =
            ResolvePeriodRanges(period, todayDate);
        var (chartFromLocal, chartToLocalExclusive, _, _, _) =
            ResolvePeriodRanges(chartPeriod, todayDate);

        var fromUtc = ToUtc(fromLocal, offset);
        var toUtc = ToUtc(toLocalExclusive, offset);
        var prevFromUtc = ToUtc(prevFromLocal, offset);
        var prevToUtc = ToUtc(prevToLocalExclusive, offset);
        var chartFromUtc = ToUtc(chartFromLocal, offset);
        var chartToUtc = ToUtc(chartToLocalExclusive, offset);

        var queryFromUtc = prevFromUtc < chartFromUtc ? prevFromUtc : chartFromUtc;
        if (fromUtc < queryFromUtc)
        {
            queryFromUtc = fromUtc;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rawSales = await db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAtUtc >= queryFromUtc && s.SoldAtUtc < toUtc)
            .Select(s => new
            {
                s.SoldAtUtc,
                s.Total,
                Items = s.Items.Select(i => new
                {
                    i.ProductId,
                    i.ProductName,
                    i.UnitSymbol,
                    i.Quantity,
                    i.ReturnedQuantity,
                    i.UnitPrice,
                    i.DiscountPercent,
                    i.TaxRate,
                    i.Subtotal,
                    i.PurchasePriceSnapshot,
                    i.Profit,
                }).ToList(),
            })
            .ToListAsync(cancellationToken);

        var salesTotal = 0m;
        var salesTicketsCount = 0;
        var previousSalesTotal = 0m;
        var grossProfitTotal = 0m;
        var subtotalWithCost = 0m;
        var itemsWithoutCostCount = 0;
        var topProductsAccumulator = new Dictionary<Guid, TopProductAccumulator>();

        var chartSalesTotal = 0m;
        var chartCostOfGoodsSold = 0m;
        var chartGrossProfitTotal = 0m;
        var chartSubtotalWithCost = 0m;
        var chartEntries = new List<ChartSaleEntry>();

        foreach (var sale in rawSales)
        {
            var saleUtc = sale.SoldAtUtc.ToUniversalTime();
            if (saleUtc >= prevFromUtc && saleUtc < prevToUtc)
            {
                previousSalesTotal += sale.Total;
            }

            var inPeriod = saleUtc >= fromUtc && saleUtc < toUtc;
            var inChart = saleUtc >= chartFromUtc && saleUtc < chartToUtc;

            if (!inPeriod && !inChart)
            {
                continue;
            }

            var saleLocal = saleUtc.ToOffset(offset);
            var saleCost = 0m;
            var saleProfit = 0m;
            var saleSubtotalWithCost = 0m;

            foreach (var item in sale.Items)
            {
                var activeQty = Math.Max(0m, item.Quantity - item.ReturnedQuantity);
                if (activeQty <= 0m)
                {
                    continue;
                }

                decimal lineSubtotal;
                decimal lineTotal;
                if (item.ReturnedQuantity > 0m)
                {
                    var activeAmounts = SalePricingCalculator.CalculateLine(
                        activeQty,
                        item.UnitPrice,
                        item.DiscountPercent,
                        item.TaxRate);
                    lineSubtotal = activeAmounts.Subtotal;
                    lineTotal = activeAmounts.LineTotal;
                }
                else
                {
                    lineSubtotal = item.Subtotal;
                    var originalAmounts = SalePricingCalculator.CalculateLine(
                        item.Quantity,
                        item.UnitPrice,
                        item.DiscountPercent,
                        item.TaxRate);
                    lineTotal = originalAmounts.LineTotal;
                }

                decimal? activeProfit = null;
                if (item.PurchasePriceSnapshot is > 0m)
                {
                    var lineCost = SalePricingCalculator.RoundCurrency(item.PurchasePriceSnapshot.Value * activeQty);
                    var lineProfit = item.ReturnedQuantity > 0m || !item.Profit.HasValue
                        ? SalePricingCalculator.RoundCurrency(lineSubtotal - lineCost)
                        : item.Profit.Value;

                    activeProfit = lineProfit;
                    saleCost += lineCost;
                    saleProfit += lineProfit;
                    saleSubtotalWithCost += lineSubtotal;
                }
                else if (inPeriod)
                {
                    itemsWithoutCostCount++;
                }

                if (inPeriod)
                {
                    if (!topProductsAccumulator.TryGetValue(item.ProductId, out var acc))
                    {
                        acc = new TopProductAccumulator(item.ProductId, item.ProductName, item.UnitSymbol);
                        topProductsAccumulator[item.ProductId] = acc;
                    }

                    acc.QuantitySold += activeQty;
                    acc.RevenueTotal += lineTotal;
                    if (activeProfit.HasValue)
                    {
                        acc.GrossProfit = (acc.GrossProfit ?? 0m) + activeProfit.Value;
                        acc.HasProfit = true;
                    }
                }
            }

            if (inPeriod)
            {
                salesTotal += sale.Total;
                salesTicketsCount++;
                grossProfitTotal += saleProfit;
                subtotalWithCost += saleSubtotalWithCost;
            }

            if (inChart)
            {
                chartSalesTotal += sale.Total;
                chartCostOfGoodsSold += saleCost;
                chartGrossProfitTotal += saleProfit;
                chartSubtotalWithCost += saleSubtotalWithCost;
                chartEntries.Add(new ChartSaleEntry(saleLocal, sale.Total, saleCost, saleProfit, saleSubtotalWithCost));
            }
        }

        salesTotal = SalePricingCalculator.RoundCurrency(salesTotal);
        previousSalesTotal = SalePricingCalculator.RoundCurrency(previousSalesTotal);
        var averageTicket = salesTicketsCount > 0
            ? SalePricingCalculator.RoundCurrency(salesTotal / salesTicketsCount)
            : 0m;

        decimal? salesChangePercent = previousSalesTotal > 0m
            ? Math.Round(((salesTotal - previousSalesTotal) / previousSalesTotal) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

        grossProfitTotal = SalePricingCalculator.RoundCurrency(grossProfitTotal);
        subtotalWithCost = SalePricingCalculator.RoundCurrency(subtotalWithCost);
        decimal? grossMarginPercent = subtotalWithCost > 0m
            ? Math.Round((grossProfitTotal / subtotalWithCost) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

        chartSalesTotal = SalePricingCalculator.RoundCurrency(chartSalesTotal);
        chartCostOfGoodsSold = SalePricingCalculator.RoundCurrency(chartCostOfGoodsSold);
        chartGrossProfitTotal = SalePricingCalculator.RoundCurrency(chartGrossProfitTotal);
        chartSubtotalWithCost = SalePricingCalculator.RoundCurrency(chartSubtotalWithCost);
        decimal? chartGrossMarginPercent = chartSubtotalWithCost > 0m
            ? Math.Round((chartGrossProfitTotal / chartSubtotalWithCost) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

        // Expenses card is always anchored to the full current local calendar month
        var monthFromDate = new DateOnly(todayDate.Year, todayDate.Month, 1);
        var monthToDate = new DateOnly(todayDate.Year, todayDate.Month, DateTime.DaysInMonth(todayDate.Year, todayDate.Month));
        var currentMonthName = EsMxCulture.DateTimeFormat.GetMonthName(todayDate.Month).ToLower(EsMxCulture);

        var rawExpenses = await db.Expenses
            .AsNoTracking()
            .Where(e => e.ExpenseDate >= monthFromDate && e.ExpenseDate <= monthToDate)
            .Select(e => e.Amount)
            .ToListAsync(cancellationToken);

        var expensesTotal = SalePricingCalculator.RoundCurrency(rawExpenses.Sum());
        var expensesCount = rawExpenses.Count;

        var activeProducts = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Barcode,
                UnitSymbol = p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
                SupplierName = p.Supplier != null ? p.Supplier.Name : null,
                p.CurrentStock,
                p.MinStock,
                p.PurchasePrice,
            })
            .ToListAsync(cancellationToken);

        var inventoryValueAtCost = SalePricingCalculator.RoundCurrency(
            activeProducts
                .Where(p => p.CurrentStock > 0m && p.PurchasePrice is > 0m)
                .Sum(p => p.CurrentStock * p.PurchasePrice!.Value));

        var lowStockCandidates = activeProducts
            .Where(p => p.CurrentStock <= 0m || (p.MinStock is > 0m && p.CurrentStock <= p.MinStock.Value))
            .ToList();

        var lowStockItems = new List<DashboardLowStockItemDto>();
        if (lowStockCandidates.Count > 0)
        {
            var rotationFromUtc = ToUtc(todayDate.AddDays(-29), offset);
            var candidateIds = lowStockCandidates.Select(c => c.Id).ToList();

            var rotationRows = await db.Sales
                .AsNoTracking()
                .Where(s => s.Status == SaleStatus.Completed &&
                    s.SoldAtUtc >= rotationFromUtc &&
                    s.SoldAtUtc < toUtc)
                .SelectMany(s => s.Items
                    .Where(i => candidateIds.Contains(i.ProductId))
                    .Select(i => new
                    {
                        i.ProductId,
                        ActiveQty = i.Quantity - i.ReturnedQuantity,
                    }))
                .ToListAsync(cancellationToken);

            var soldByProduct = rotationRows
                .Where(r => r.ActiveQty > 0m)
                .GroupBy(r => r.ProductId)
                .ToDictionary(g => g.Key, g => SalePricingCalculator.RoundQuantity(g.Sum(x => x.ActiveQty)));

            lowStockItems = lowStockCandidates
                .Select(c => new DashboardLowStockItemDto(
                    ProductId: c.Id,
                    Name: c.Name,
                    Barcode: c.Barcode,
                    UnitSymbol: c.UnitSymbol,
                    SupplierName: c.SupplierName,
                    CurrentStock: c.CurrentStock,
                    MinStock: c.MinStock,
                    UnitsSoldLast30Days: soldByProduct.GetValueOrDefault(c.Id, 0m),
                    IsOutOfStock: c.CurrentStock <= 0m))
                .OrderByDescending(i => i.UnitsSoldLast30Days)
                .ThenBy(i => i.CurrentStock)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();
        }

        var topProducts = topProductsAccumulator.Values
            .Select(a => new DashboardTopProductDto(
                ProductId: a.ProductId,
                Name: a.Name,
                UnitSymbol: a.UnitSymbol,
                QuantitySold: SalePricingCalculator.RoundQuantity(a.QuantitySold),
                RevenueTotal: SalePricingCalculator.RoundCurrency(a.RevenueTotal),
                GrossProfit: a.HasProfit && a.GrossProfit.HasValue
                    ? SalePricingCalculator.RoundCurrency(a.GrossProfit.Value)
                    : null))
            .OrderByDescending(p => p.GrossProfit.HasValue)
            .ThenByDescending(p => p.GrossProfit ?? 0m)
            .ThenByDescending(p => p.RevenueTotal)
            .ThenByDescending(p => p.QuantitySold)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        var profitabilitySeries = BuildProfitabilitySeries(
            chartPeriod,
            chartFromLocal,
            chartToLocalExclusive,
            chartEntries);

        return new DashboardSummaryDto(
            Period: period,
            ChartPeriod: chartPeriod,
            PeriodRangeLabel: rangeLabel,
            CurrentMonthName: currentMonthName,
            SalesTotal: salesTotal,
            PreviousPeriodSalesTotal: previousSalesTotal,
            SalesChangePercent: salesChangePercent,
            SalesTicketsCount: salesTicketsCount,
            AverageTicket: averageTicket,
            GrossProfitTotal: grossProfitTotal,
            GrossMarginPercent: grossMarginPercent,
            ItemsWithoutCostCount: itemsWithoutCostCount,
            ExpensesTotal: expensesTotal,
            ExpensesCount: expensesCount,
            InventoryValueAtCost: inventoryValueAtCost,
            ActiveProductsCount: activeProducts.Count,
            LowStockTotalCount: lowStockCandidates.Count,
            ChartSalesTotal: chartSalesTotal,
            ChartCostOfGoodsSold: chartCostOfGoodsSold,
            ChartGrossProfitTotal: chartGrossProfitTotal,
            ChartGrossMarginPercent: chartGrossMarginPercent,
            ProfitabilitySeries: profitabilitySeries,
            LowStockItems: lowStockItems,
            TopProducts: topProducts);
    }

    private static (
        DateTime FromLocal,
        DateTime ToLocalExclusive,
        DateTime PrevFromLocal,
        DateTime PrevToLocalExclusive,
        string RangeLabel) ResolvePeriodRanges(DashboardPeriod period, DateTime todayDate)
    {
        switch (period)
        {
            case DashboardPeriod.Last7Days:
            {
                var from = todayDate.AddDays(-6);
                var toExcl = todayDate.AddDays(1);
                var fromDate = DateOnly.FromDateTime(from);
                var toDate = DateOnly.FromDateTime(todayDate);
                var label = $"Últimos 7 días · {fromDate.ToString("dd MMM", EsMxCulture)} – {toDate.ToString("dd MMM yyyy", EsMxCulture)}";
                return (from, toExcl, todayDate.AddDays(-13), from, label);
            }

            case DashboardPeriod.ThisMonth:
            {
                var from = new DateTime(todayDate.Year, todayDate.Month, 1);
                var toExcl = todayDate.AddDays(1);
                var prevMonthStart = from.AddMonths(-1);
                var prevDays = Math.Min(todayDate.Day, DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month));
                var fromDate = DateOnly.FromDateTime(from);
                var monthName = EsMxCulture.TextInfo.ToTitleCase(fromDate.ToString("MMMM yyyy", EsMxCulture));
                var label = $"Este mes · {monthName}";
                return (from, toExcl, prevMonthStart, prevMonthStart.AddDays(prevDays), label);
            }

            case DashboardPeriod.Today:
            default:
            {
                var from = todayDate;
                var toExcl = todayDate.AddDays(1);
                var fromDate = DateOnly.FromDateTime(todayDate);
                var label = $"Hoy · {fromDate.ToString("dd MMM yyyy", EsMxCulture)}";
                return (from, toExcl, todayDate.AddDays(-1), from, label);
            }
        }
    }

    private static List<DashboardProfitabilityPointDto> BuildProfitabilitySeries(
        DashboardPeriod chartPeriod,
        DateTime fromLocal,
        DateTime toLocalExclusive,
        IReadOnlyList<ChartSaleEntry> entries)
    {
        if (chartPeriod == DashboardPeriod.Today)
        {
            var byHour = entries
                .GroupBy(e => e.LocalAt.Hour)
                .ToDictionary(
                    g => g.Key,
                    g => new BucketTotals(
                        SalePricingCalculator.RoundCurrency(g.Sum(x => x.SalesTotal)),
                        SalePricingCalculator.RoundCurrency(g.Sum(x => x.CostOfGoodsSold)),
                        SalePricingCalculator.RoundCurrency(g.Sum(x => x.GrossProfit)),
                        SalePricingCalculator.RoundCurrency(g.Sum(x => x.SubtotalWithCost))));

            var startHour = 7;
            var endHour = 21;
            foreach (var h in byHour.Keys)
            {
                if (h < startHour)
                {
                    startHour = h;
                }

                if (h > endHour)
                {
                    endHour = h;
                }
            }

            var points = new List<DashboardProfitabilityPointDto>(endHour - startHour + 1);
            for (var hour = startHour; hour <= endHour; hour++)
            {
                points.Add(CreatePoint(
                    label: $"{hour:00}h",
                    tooltipLabel: $"{hour:00}:00 – {hour:00}:59",
                    byHour.GetValueOrDefault(hour)));
            }

            return points;
        }

        var byDay = entries
            .GroupBy(e => DateOnly.FromDateTime(e.LocalAt.Date))
            .ToDictionary(
                g => g.Key,
                g => new BucketTotals(
                    SalePricingCalculator.RoundCurrency(g.Sum(x => x.SalesTotal)),
                    SalePricingCalculator.RoundCurrency(g.Sum(x => x.CostOfGoodsSold)),
                    SalePricingCalculator.RoundCurrency(g.Sum(x => x.GrossProfit)),
                    SalePricingCalculator.RoundCurrency(g.Sum(x => x.SubtotalWithCost))));

        var dayPoints = new List<DashboardProfitabilityPointDto>();
        for (var day = fromLocal.Date; day < toLocalExclusive.Date; day = day.AddDays(1))
        {
            var date = DateOnly.FromDateTime(day);
            var shortLabel = chartPeriod == DashboardPeriod.Last7Days
                ? date.ToString("ddd dd", EsMxCulture)
                : date.ToString("dd", EsMxCulture);

            dayPoints.Add(CreatePoint(
                label: shortLabel,
                tooltipLabel: date.ToString("dd MMM yyyy", EsMxCulture),
                byDay.GetValueOrDefault(date)));
        }

        return dayPoints;
    }

    private static DashboardProfitabilityPointDto CreatePoint(
        string label,
        string tooltipLabel,
        BucketTotals? bucket)
    {
        if (bucket is null)
        {
            return new DashboardProfitabilityPointDto(label, tooltipLabel, 0m, 0m, 0m, null);
        }

        decimal? margin = bucket.SubtotalWithCost > 0m
            ? Math.Round((bucket.GrossProfit / bucket.SubtotalWithCost) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

        return new DashboardProfitabilityPointDto(
            Label: label,
            TooltipLabel: tooltipLabel,
            SalesTotal: bucket.SalesTotal,
            CostOfGoodsSold: bucket.CostOfGoodsSold,
            GrossProfit: bucket.GrossProfit,
            GrossMarginPercent: margin);
    }

    private static DateTimeOffset ToUtc(DateTime localDateTime, TimeSpan offset)
        => new DateTimeOffset(localDateTime, offset).ToUniversalTime();

    private sealed record ChartSaleEntry(
        DateTimeOffset LocalAt,
        decimal SalesTotal,
        decimal CostOfGoodsSold,
        decimal GrossProfit,
        decimal SubtotalWithCost);

    private sealed record BucketTotals(
        decimal SalesTotal,
        decimal CostOfGoodsSold,
        decimal GrossProfit,
        decimal SubtotalWithCost);

    private sealed class TopProductAccumulator
    {
        public TopProductAccumulator(Guid productId, string name, string unitSymbol)
        {
            ProductId = productId;
            Name = name;
            UnitSymbol = unitSymbol;
        }

        public Guid ProductId { get; }

        public string Name { get; }

        public string UnitSymbol { get; }

        public decimal QuantitySold { get; set; }

        public decimal RevenueTotal { get; set; }

        public decimal? GrossProfit { get; set; }

        public bool HasProfit { get; set; }
    }
}
