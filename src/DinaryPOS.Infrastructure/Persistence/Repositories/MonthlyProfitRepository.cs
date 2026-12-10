using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Domain.Sales;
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
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rawSales = await db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed)
            .Select(s => new
            {
                s.SoldAtUtc,
                s.Total,
                s.TaxTotal,
                Items = s.Items.Select(i => new
                {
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

        var rawExpenses = await db.Expenses
            .AsNoTracking()
            .Select(e => new
            {
                e.ExpenseDate,
                e.Amount,
            })
            .ToListAsync(cancellationToken);

        var buckets = new Dictionary<(int Year, int Month), MonthAccumulator>();

        foreach (var sale in rawSales)
        {
            var localSoldAt = sale.SoldAtUtc.ToUniversalTime().ToOffset(localOffset);
            var key = (localSoldAt.Year, localSoldAt.Month);
            if (!buckets.TryGetValue(key, out var acc))
            {
                acc = new MonthAccumulator();
                buckets[key] = acc;
            }

            acc.RevenueTotal += sale.Total;
            acc.TaxTotal += sale.TaxTotal;
            acc.SalesTicketsCount++;

            foreach (var item in sale.Items)
            {
                var activeQty = Math.Max(0m, item.Quantity - item.ReturnedQuantity);
                if (activeQty <= 0m)
                {
                    continue;
                }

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
        }

        foreach (var expense in rawExpenses)
        {
            var key = (expense.ExpenseDate.Year, expense.ExpenseDate.Month);
            if (!buckets.TryGetValue(key, out var acc))
            {
                acc = new MonthAccumulator();
                buckets[key] = acc;
            }

            acc.ExpensesTotal += expense.Amount;
            acc.ExpensesCount++;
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
                var tax = SalePricingCalculator.RoundCurrency(acc.TaxTotal);
                var grossProfit = SalePricingCalculator.RoundCurrency(acc.RegisteredGrossProfit);
                var netProfit = SalePricingCalculator.RoundCurrency(grossProfit - expenses);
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
                    ItemsWithoutCostCount: acc.ItemsWithoutCostCount);
            })
            .ToList();

        var summary = new MonthlyProfitSummaryDto(
            MonthsCount: rows.Count,
            RevenueTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.RevenueTotal)),
            CostOfGoodsSold: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.CostOfGoodsSold)),
            ExpensesTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.ExpensesTotal)),
            TaxTotal: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.TaxTotal)),
            NetProfit: SalePricingCalculator.RoundCurrency(rows.Sum(r => r.NetProfit)),
            ItemsWithoutCostCount: rows.Sum(r => r.ItemsWithoutCostCount));

        return new MonthlyProfitResultDto(rows, summary);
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

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var firstDay = new DateOnly(year, month, 1);
        var lastDay = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

        var categories = await db.ExpenseCategories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        var raw = await db.Expenses
            .AsNoTracking()
            .Where(e => e.ExpenseDate >= firstDay && e.ExpenseDate <= lastDay)
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.CreatedAtUtc)
            .Select(e => new
            {
                e.Id,
                e.ExpenseDate,
                e.ExpenseCategoryId,
                e.Concept,
                e.Notes,
                e.UserNameSnapshot,
                e.Amount,
            })
            .ToListAsync(cancellationToken);

        return raw
            .Select(e => new MonthlyExpenseDetailDto(
                Id: e.Id,
                ExpenseDate: e.ExpenseDate,
                CategoryName: e.ExpenseCategoryId.HasValue && categories.TryGetValue(e.ExpenseCategoryId.Value, out var catName)
                    ? catName
                    : "Sin categoría",
                Concept: e.Concept,
                Notes: e.Notes,
                UserName: e.UserNameSnapshot,
                Amount: e.Amount))
            .ToList();
    }

    private sealed class MonthAccumulator
    {
        public decimal RevenueTotal { get; set; }
        public decimal CostOfGoodsSold { get; set; }
        public decimal ExpensesTotal { get; set; }
        public int ExpensesCount { get; set; }
        public decimal TaxTotal { get; set; }
        public decimal RegisteredGrossProfit { get; set; }
        public int SalesTicketsCount { get; set; }
        public int ItemsWithoutCostCount { get; set; }
    }
}
