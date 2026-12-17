using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Shrinkages;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class MonthlyProfitRepository : IMonthlyProfitRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public MonthlyProfitRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<MonthlyProfitResultDto> GetMonthlyProfitAsync(
        TimeSpan localOffset,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var rawSales = await db.Sales
                .AsNoTracking()
                .Where(s => s.Status == SaleStatus.Completed)
                .Select(s => new
                {
                    s.SoldAtUtc,
                    s.Total,
                    s.TaxTotal,
                })
                .ToListAsync(cancellationToken);

            var rawSaleItems = await db.SaleItems
                .AsNoTracking()
                .Where(i => i.Quantity > i.ReturnedQuantity)
                .Join(
                    db.Sales.AsNoTracking().Where(s => s.Status == SaleStatus.Completed),
                    i => i.SaleId,
                    s => s.Id,
                    (i, s) => new
                    {
                        s.SoldAtUtc,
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

            var monthlyExpenses = await db.Expenses
                .AsNoTracking()
                .GroupBy(e => new { e.ExpenseDate.Year, e.ExpenseDate.Month })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    Total = g.Sum(e => e.Amount),
                    Count = g.Count(),
                })
                .ToListAsync(cancellationToken);

            var rawShrinkages = await db.Shrinkages
                .AsNoTracking()
                .Where(s => s.Status == ShrinkageStatus.Completed)
                .Select(s => new
                {
                    EffectiveAtUtc = s.CompletedAtUtc ?? s.UpdatedAtUtc,
                    s.TotalCost,
                    s.ItemsWithoutCostCount,
                })
                .ToListAsync(cancellationToken);

            var buckets = new Dictionary<(int Year, int Month), MonthAccumulator>();

            foreach (var sale in rawSales)
            {
                var localSoldAt = sale.SoldAtUtc.ToUniversalTime().ToOffset(localOffset);
                var acc = GetOrCreateBucket(buckets, localSoldAt.Year, localSoldAt.Month);
                acc.RevenueTotal += sale.Total;
                acc.TaxTotal += sale.TaxTotal;
                acc.SalesTicketsCount++;
            }

            foreach (var item in rawSaleItems)
            {
                var activeQty = Math.Max(0m, item.Quantity - item.ReturnedQuantity);
                if (activeQty <= 0m)
                {
                    continue;
                }

                var localSoldAt = item.SoldAtUtc.ToUniversalTime().ToOffset(localOffset);
                var acc = GetOrCreateBucket(buckets, localSoldAt.Year, localSoldAt.Month);

                var lineSubtotal = item.ReturnedQuantity > 0m
                    ? SalePricingCalculator.CalculateLine(
                        activeQty,
                        item.UnitPrice,
                        item.DiscountPercent,
                        item.TaxRate).Subtotal
                    : item.Subtotal;

                if (item.PurchasePriceSnapshot is > 0m)
                {
                    var lineCost = SalePricingCalculator.RoundCurrency(item.PurchasePriceSnapshot.Value * activeQty);
                    var lineProfit = item.ReturnedQuantity > 0m || !item.Profit.HasValue
                        ? SalePricingCalculator.RoundCurrency(lineSubtotal - lineCost)
                        : item.Profit.Value;

                    acc.CostOfGoodsSold += lineCost;
                    acc.RegisteredGrossProfit += lineProfit;
                }
                else
                {
                    acc.ItemsWithoutCostCount++;
                }
            }

            foreach (var expenseMonth in monthlyExpenses)
            {
                var acc = GetOrCreateBucket(buckets, expenseMonth.Year, expenseMonth.Month);
                acc.ExpensesTotal += expenseMonth.Total;
                acc.ExpensesCount += expenseMonth.Count;
            }

            foreach (var shrinkage in rawShrinkages)
            {
                var localCompletedAt = shrinkage.EffectiveAtUtc.ToUniversalTime().ToOffset(localOffset);
                var acc = GetOrCreateBucket(buckets, localCompletedAt.Year, localCompletedAt.Month);
                acc.ShrinkagesTotal += shrinkage.TotalCost;
                acc.ShrinkagesCount++;
                acc.ShrinkageItemsWithoutCostCount += shrinkage.ItemsWithoutCostCount;
            }

            var rows = buckets
                .OrderByDescending(kvp => kvp.Key.Year)
                .ThenByDescending(kvp => kvp.Key.Month)
                .Select(kvp =>
                {
                    var (year, month) = kvp.Key;
                    var acc = kvp.Value;
                    var revenue = SalePricingCalculator.RoundCurrency(acc.RevenueTotal);
                    var cost = SalePricingCalculator.RoundCurrency(acc.CostOfGoodsSold);
                    var expenses = SalePricingCalculator.RoundCurrency(acc.ExpensesTotal);
                    var shrinkages = SalePricingCalculator.RoundCurrency(acc.ShrinkagesTotal);
                    var tax = SalePricingCalculator.RoundCurrency(acc.TaxTotal);
                    var grossProfit = SalePricingCalculator.RoundCurrency(acc.RegisteredGrossProfit);
                    var netProfit = SalePricingCalculator.RoundCurrency(grossProfit - expenses - shrinkages);
                    var label = string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}");

                    return new MonthlyProfitRowDto(
                        Year: year,
                        Month: month,
                        YearMonthLabel: label,
                        RevenueTotal: revenue,
                        CostOfGoodsSold: cost,
                        ExpensesTotal: expenses,
                        ExpensesCount: acc.ExpensesCount,
                        TaxTotal: tax,
                        RegisteredGrossProfit: grossProfit,
                        NetProfit: netProfit,
                        SalesTicketsCount: acc.SalesTicketsCount,
                        ItemsWithoutCostCount: acc.ItemsWithoutCostCount,
                        ShrinkagesTotal: shrinkages,
                        ShrinkagesCount: acc.ShrinkagesCount,
                        ShrinkageItemsWithoutCostCount: acc.ShrinkageItemsWithoutCostCount);
                })
                .ToList();

            var summary = new MonthlyProfitSummaryDto(
                MonthsCount: rows.Count,
                RevenueTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.RevenueTotal)),
                CostOfGoodsSold: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.CostOfGoodsSold)),
                ExpensesTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.ExpensesTotal)),
                TaxTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.TaxTotal)),
                NetProfit: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.NetProfit)),
                ItemsWithoutCostCount: rows.Sum(r => r.ItemsWithoutCostCount),
                ShrinkagesTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.ShrinkagesTotal)),
                ShrinkageItemsWithoutCostCount: rows.Sum(r => r.ShrinkageItemsWithoutCostCount));

            return new MonthlyProfitResultDto(rows, summary);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<MonthlyExpenseDetailDto>> GetMonthlyExpenseDetailsAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        if (year < 1 || month is < 1 or > 12)
        {
            return [];
        }

        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var firstDay = new DateOnly(year, month, 1);
            var lastDay = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

            return await db.Expenses
                .AsNoTracking()
                .Where(e => e.ExpenseDate >= firstDay && e.ExpenseDate <= lastDay)
                .OrderByDescending(e => e.ExpenseDate)
                .ThenByDescending(e => e.CreatedAtUtc)
                .ThenByDescending(e => e.Id)
                .LeftJoin(
                    db.ExpenseCategories.AsNoTracking(),
                    e => e.ExpenseCategoryId,
                    c => (Guid?)c.Id,
                    (e, c) => new MonthlyExpenseDetailDto(
                        e.Id,
                        e.ExpenseDate,
                        c != null ? c.Name : "Sin categoría",
                        e.Concept,
                        e.Notes,
                        e.UserNameSnapshot,
                        e.Amount))
                .ToListAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<MonthlyShrinkageDetailDto>> GetMonthlyShrinkageDetailsAsync(
        int year,
        int month,
        TimeSpan localOffset,
        CancellationToken cancellationToken = default)
    {
        if (year < 1 || month is < 1 or > 12)
        {
            return [];
        }

        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var localStart = new DateTimeOffset(year, month, 1, 0, 0, 0, localOffset);
            var localEnd = new DateTimeOffset(year, month, DateTime.DaysInMonth(year, month), 23, 59, 59, 999, localOffset)
                .AddTicks(9999);
            var queryFromUtc = localStart.ToUniversalTime().AddDays(-1);
            var queryToUtc = localEnd.ToUniversalTime().AddDays(1);

            var candidates = await db.Shrinkages
                .AsNoTracking()
                .Where(s => s.Status == ShrinkageStatus.Completed)
                .Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= queryFromUtc &&
                            (s.CompletedAtUtc ?? s.UpdatedAtUtc) <= queryToUtc)
                .OrderByDescending(s => s.CompletedAtUtc ?? s.UpdatedAtUtc)
                .ThenByDescending(s => s.Folio)
                .ThenByDescending(s => s.Id)
                .Select(s => new
                {
                    s.Id,
                    s.Folio,
                    EffectiveAtUtc = s.CompletedAtUtc ?? s.UpdatedAtUtc,
                    s.Notes,
                    s.UserNameSnapshot,
                    ItemsCount = s.Items.Count(),
                    s.TotalUnits,
                    s.TotalCost,
                    s.ItemsWithoutCostCount,
                })
                .ToListAsync(cancellationToken);

            return candidates
                .Where(c =>
                {
                    var localDt = c.EffectiveAtUtc.ToUniversalTime().ToOffset(localOffset);
                    return localDt.Year == year && localDt.Month == month;
                })
                .Select(c => new MonthlyShrinkageDetailDto(
                    ShrinkageId: c.Id,
                    FolioDisplay: $"#M{c.Folio:D5}",
                    CompletedAtUtc: c.EffectiveAtUtc,
                    Notes: c.Notes,
                    UserName: c.UserNameSnapshot,
                    ItemsCount: c.ItemsCount,
                    TotalUnits: c.TotalUnits,
                    TotalCost: c.TotalCost,
                    ItemsWithoutCostCount: c.ItemsWithoutCostCount))
                .ToList();
        }, cancellationToken);
    }

    private static MonthAccumulator GetOrCreateBucket(
        Dictionary<(int Year, int Month), MonthAccumulator> buckets,
        int year,
        int month)
    {
        var key = (year, month);
        if (!buckets.TryGetValue(key, out var acc))
        {
            acc = new MonthAccumulator();
            buckets[key] = acc;
        }

        return acc;
    }

    private sealed class MonthAccumulator
    {
        public decimal RevenueTotal { get; set; }
        public decimal CostOfGoodsSold { get; set; }
        public decimal ExpensesTotal { get; set; }
        public int ExpensesCount { get; set; }
        public decimal ShrinkagesTotal { get; set; }
        public int ShrinkagesCount { get; set; }
        public int ShrinkageItemsWithoutCostCount { get; set; }
        public decimal TaxTotal { get; set; }
        public decimal RegisteredGrossProfit { get; set; }
        public int SalesTicketsCount { get; set; }
        public int ItemsWithoutCostCount { get; set; }
    }
}
