using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Shrinkage;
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
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default)
    {
        var offset = localNow.Offset;
        var todayDate = localNow.Date;
        var (fromLocal, toLocalExclusive, prevFromLocal, prevToLocalExclusive, fromDate, toDate, rangeLabel) =
            ResolvePeriodRanges(period, todayDate);

        var fromUtc = ToUtc(fromLocal, offset);
        var toUtc = ToUtc(toLocalExclusive, offset);
        var prevFromUtc = ToUtc(prevFromLocal, offset);
        var prevToUtc = ToUtc(prevToLocalExclusive, offset);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rawSales = await db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAtUtc >= prevFromUtc && s.SoldAtUtc < toUtc)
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

        var currentSales = new List<(DateTimeOffset LocalAt, decimal Total)>();
        var previousSalesTotal = 0m;
        var grossProfitTotal = 0m;
        var subtotalWithCost = 0m;
        var itemsWithoutCostCount = 0;
        var topProductsAccumulator = new Dictionary<Guid, TopProductAccumulator>();

        foreach (var sale in rawSales)
        {
            var saleUtc = sale.SoldAtUtc.ToUniversalTime();
            if (saleUtc >= fromUtc && saleUtc < toUtc)
            {
                var saleLocal = saleUtc.ToOffset(offset);
                currentSales.Add((saleLocal, sale.Total));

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
                        var lineProfit = item.ReturnedQuantity > 0m || !item.Profit.HasValue
                            ? SalePricingCalculator.RoundCurrency(
                                lineSubtotal - SalePricingCalculator.RoundCurrency(item.PurchasePriceSnapshot.Value * activeQty))
                            : item.Profit.Value;

                        activeProfit = lineProfit;
                        grossProfitTotal += lineProfit;
                        subtotalWithCost += lineSubtotal;
                    }
                    else
                    {
                        itemsWithoutCostCount++;
                    }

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
            else if (saleUtc >= prevFromUtc && saleUtc < prevToUtc)
            {
                previousSalesTotal += sale.Total;
            }
        }

        var salesTotal = SalePricingCalculator.RoundCurrency(currentSales.Sum(s => s.Total));
        previousSalesTotal = SalePricingCalculator.RoundCurrency(previousSalesTotal);
        var salesTicketsCount = currentSales.Count;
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

        var rawPurchases = await db.Purchases
            .AsNoTracking()
            .Where(p => p.Status == PurchaseStatus.Completed &&
                (p.CompletedAtUtc ?? p.UpdatedAtUtc) >= fromUtc &&
                (p.CompletedAtUtc ?? p.UpdatedAtUtc) < toUtc)
            .Select(p => new
            {
                OccurredAtUtc = p.CompletedAtUtc ?? p.UpdatedAtUtc,
                p.Total,
            })
            .ToListAsync(cancellationToken);

        var currentPurchases = rawPurchases
            .Select(p => (LocalAt: p.OccurredAtUtc.ToUniversalTime().ToOffset(offset), p.Total))
            .ToList();
        var periodPurchasesTotal = SalePricingCalculator.RoundCurrency(currentPurchases.Sum(p => p.Total));

        var rawExpenses = await db.Expenses
            .AsNoTracking()
            .Where(e => e.ExpenseDate >= fromDate && e.ExpenseDate <= toDate)
            .Select(e => e.Amount)
            .ToListAsync(cancellationToken);

        var expensesTotal = SalePricingCalculator.RoundCurrency(rawExpenses.Sum());
        var expensesCount = rawExpenses.Count;

        var rawShrinkages = await db.Shrinkages
            .AsNoTracking()
            .Where(s => s.Status == ShrinkageStatus.Completed &&
                (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= fromUtc &&
                (s.CompletedAtUtc ?? s.UpdatedAtUtc) < toUtc)
            .Select(s => s.TotalCostLoss)
            .ToListAsync(cancellationToken);

        var shrinkageCostLossTotal = SalePricingCalculator.RoundCurrency(rawShrinkages.Sum());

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
            .OrderByDescending(p => p.RevenueTotal)
            .ThenByDescending(p => p.QuantitySold)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        var cashFlowSeries = BuildCashFlowSeries(
            period,
            fromLocal,
            toLocalExclusive,
            currentSales,
            currentPurchases);

        return new DashboardSummaryDto(
            Period: period,
            PeriodRangeLabel: rangeLabel,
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
            ShrinkageCostLossTotal: shrinkageCostLossTotal,
            InventoryValueAtCost: inventoryValueAtCost,
            ActiveProductsCount: activeProducts.Count,
            LowStockTotalCount: lowStockCandidates.Count,
            PeriodPurchasesTotal: periodPurchasesTotal,
            CashFlowSeries: cashFlowSeries,
            LowStockItems: lowStockItems,
            TopProducts: topProducts);
    }

    private static (
        DateTime FromLocal,
        DateTime ToLocalExclusive,
        DateTime PrevFromLocal,
        DateTime PrevToLocalExclusive,
        DateOnly FromDate,
        DateOnly ToDate,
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
                return (from, toExcl, todayDate.AddDays(-13), from, fromDate, toDate, label);
            }

            case DashboardPeriod.ThisMonth:
            {
                var from = new DateTime(todayDate.Year, todayDate.Month, 1);
                var toExcl = todayDate.AddDays(1);
                var prevMonthStart = from.AddMonths(-1);
                var prevDays = Math.Min(todayDate.Day, DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month));
                var fromDate = DateOnly.FromDateTime(from);
                var toDate = new DateOnly(todayDate.Year, todayDate.Month, DateTime.DaysInMonth(todayDate.Year, todayDate.Month));
                var monthName = EsMxCulture.TextInfo.ToTitleCase(fromDate.ToString("MMMM yyyy", EsMxCulture));
                var label = $"Este mes · {monthName}";
                return (from, toExcl, prevMonthStart, prevMonthStart.AddDays(prevDays), fromDate, toDate, label);
            }

            case DashboardPeriod.Today:
            default:
            {
                var from = todayDate;
                var toExcl = todayDate.AddDays(1);
                var fromDate = DateOnly.FromDateTime(todayDate);
                var label = $"Hoy · {fromDate.ToString("dd MMM yyyy", EsMxCulture)}";
                return (from, toExcl, todayDate.AddDays(-1), from, fromDate, fromDate, label);
            }
        }
    }

    private static List<DashboardCashFlowPointDto> BuildCashFlowSeries(
        DashboardPeriod period,
        DateTime fromLocal,
        DateTime toLocalExclusive,
        IReadOnlyList<(DateTimeOffset LocalAt, decimal Total)> sales,
        IReadOnlyList<(DateTimeOffset LocalAt, decimal Total)> purchases)
    {
        if (period == DashboardPeriod.Today)
        {
            var salesByHour = sales
                .GroupBy(s => s.LocalAt.Hour)
                .ToDictionary(g => g.Key, g => SalePricingCalculator.RoundCurrency(g.Sum(x => x.Total)));

            var purchasesByHour = purchases
                .GroupBy(p => p.LocalAt.Hour)
                .ToDictionary(g => g.Key, g => SalePricingCalculator.RoundCurrency(g.Sum(x => x.Total)));

            var startHour = 7;
            var endHour = 21;
            foreach (var h in salesByHour.Keys.Concat(purchasesByHour.Keys))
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

            var points = new List<DashboardCashFlowPointDto>(endHour - startHour + 1);
            for (var hour = startHour; hour <= endHour; hour++)
            {
                points.Add(new DashboardCashFlowPointDto(
                    Label: $"{hour:00}h",
                    TooltipLabel: $"{hour:00}:00 – {hour:00}:59",
                    SalesTotal: salesByHour.GetValueOrDefault(hour, 0m),
                    PurchasesTotal: purchasesByHour.GetValueOrDefault(hour, 0m)));
            }

            return points;
        }

        var salesByDay = sales
            .GroupBy(s => DateOnly.FromDateTime(s.LocalAt.Date))
            .ToDictionary(g => g.Key, g => SalePricingCalculator.RoundCurrency(g.Sum(x => x.Total)));

        var purchasesByDay = purchases
            .GroupBy(p => DateOnly.FromDateTime(p.LocalAt.Date))
            .ToDictionary(g => g.Key, g => SalePricingCalculator.RoundCurrency(g.Sum(x => x.Total)));

        var dayPoints = new List<DashboardCashFlowPointDto>();
        for (var day = fromLocal.Date; day < toLocalExclusive.Date; day = day.AddDays(1))
        {
            var date = DateOnly.FromDateTime(day);
            var shortLabel = period == DashboardPeriod.Last7Days
                ? date.ToString("ddd dd", EsMxCulture)
                : date.ToString("dd", EsMxCulture);

            dayPoints.Add(new DashboardCashFlowPointDto(
                Label: shortLabel,
                TooltipLabel: date.ToString("dd MMM yyyy", EsMxCulture),
                SalesTotal: salesByDay.GetValueOrDefault(date, 0m),
                PurchasesTotal: purchasesByDay.GetValueOrDefault(date, 0m)));
        }

        return dayPoints;
    }

    private static DateTimeOffset ToUtc(DateTime localDateTime, TimeSpan offset)
        => new DateTimeOffset(localDateTime, offset).ToUniversalTime();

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
