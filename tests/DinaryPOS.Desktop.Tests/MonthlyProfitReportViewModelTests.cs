using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Reports;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class MonthlyProfitReportViewModelTests
{
    private sealed class FakeMonthlyProfitRepository : IMonthlyProfitRepository
    {
        public MonthlyProfitResultDto Result { get; set; } = new([], new(0, 0m, 0m, 0m, 0m, 0m, 0));

        public Dictionary<(int Year, int Month), IReadOnlyList<MonthlyExpenseDetailDto>> Details { get; } = [];

        public Dictionary<(int Year, int Month), IReadOnlyList<MonthlyShrinkageDetailDto>> ShrinkageDetails { get; } = [];

        public Task<MonthlyProfitResultDto> GetMonthlyProfitAsync(
            TimeSpan localOffset,
            CancellationToken cancellationToken = default)
            => Task.FromResult(Result);

        public Task<IReadOnlyList<MonthlyExpenseDetailDto>> GetMonthlyExpenseDetailsAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default)
            => Task.FromResult(Details.TryGetValue((year, month), out var list) ? list : Array.Empty<MonthlyExpenseDetailDto>());

        public Task<IReadOnlyList<MonthlyShrinkageDetailDto>> GetMonthlyShrinkageDetailsAsync(
            int year,
            int month,
            TimeSpan localOffset,
            CancellationToken cancellationToken = default)
            => Task.FromResult(ShrinkageDetails.TryGetValue((year, month), out var list) ? list : Array.Empty<MonthlyShrinkageDetailDto>());
    }

    private static List<MonthlyProfitRowDto> BuildMonths(int count)
    {
        var list = new List<MonthlyProfitRowDto>(count);
        var cursor = new DateOnly(2026, 12, 1);
        for (var i = 0; i < count; i++)
        {
            var dt = cursor.AddMonths(-i);
            var net = i % 3 == 0 ? -150m : 800m;
            list.Add(new MonthlyProfitRowDto(
                Year: dt.Year,
                Month: dt.Month,
                YearMonthLabel: $"{dt.Year:D4}-{dt.Month:D2}",
                RevenueTotal: 2000m,
                CostOfGoodsSold: 1000m,
                ExpensesTotal: i % 3 == 0 ? 1150m : 200m,
                ExpensesCount: 2,
                TaxTotal: 160m,
                RegisteredGrossProfit: 1000m,
                NetProfit: net,
                SalesTicketsCount: 15,
                ItemsWithoutCostCount: i == 0 ? 2 : 0));
        }

        return list;
    }

    [Fact]
    public async Task PaginationAndSummary_DefaultsTo25SupportsPageSizeChangeAndNumbersRowsConsecutively()
    {
        var repo = new FakeMonthlyProfitRepository();
        var rows = BuildMonths(30);
        repo.Result = new MonthlyProfitResultDto(
            rows,
            new MonthlyProfitSummaryDto(30, 60000m, 30000m, 15500m, 4800m, 14500m, 2));

        var vm = new MonthlyProfitReportViewModel(new GetMonthlyProfitHandler(repo), new GetMonthlyExpenseDetailsHandler(repo));
        await vm.LoadAsync();

        // Default page size 25
        Assert.Equal(25, vm.Pagination.SelectedPageSizeOption.PageSize);
        Assert.Equal(25, vm.VisibleRows.Count);
        Assert.Equal(1, vm.VisibleRows[0].RowNumber);
        Assert.Equal("2026-12", vm.VisibleRows[0].YearMonthLabel);
        Assert.True(vm.VisibleRows[0].IsNetProfitNegative);
        Assert.Equal("-$150.00", vm.VisibleRows[0].NetProfitText);
        Assert.True(vm.VisibleRows[0].HasItemsWithoutCost);
        Assert.Equal("2 sin costo", vm.VisibleRows[0].ItemsWithoutCostBadge);
        Assert.Equal(25, vm.VisibleRows[^1].RowNumber);

        // Next page -> rows 26..30
        vm.Pagination.NextPageCommand.Execute(null);
        Assert.Equal(5, vm.VisibleRows.Count);
        Assert.Equal(26, vm.VisibleRows[0].RowNumber);
        Assert.Equal(30, vm.VisibleRows[^1].RowNumber);

        // Switch page size to "Todos" (null)
        vm.Pagination.SelectedPageSizeOption = PageSizeOption.DefaultOptions.First(o => o.PageSize is null);
        Assert.Equal(30, vm.VisibleRows.Count);
        Assert.Equal(1, vm.VisibleRows[0].RowNumber);
        Assert.Equal(30, vm.VisibleRows[^1].RowNumber);
        Assert.Equal(30, vm.MonthsCount);
        Assert.True(vm.HasTaxSummary);
        Assert.Equal("$14,500.00", vm.TotalNetProfitText);
        Assert.True(vm.HasItemsWithoutCost);
    }

    [Fact]
    public async Task ViewExpensesCommand_OpensBreakdownModalForSelectedMonth()
    {
        var repo = new FakeMonthlyProfitRepository();
        var rows = BuildMonths(2);
        repo.Result = new MonthlyProfitResultDto(
            rows,
            new MonthlyProfitSummaryDto(2, 4000m, 2000m, 1350m, 320m, 650m, 0));

        repo.Details[(2026, 12)] =
        [
            new MonthlyExpenseDetailDto(
                Guid.CreateVersion7(),
                new DateOnly(2026, 12, 5),
                "Renta",
                "Renta local",
                "Recibo dic",
                "Rosa",
                1000m),
            new MonthlyExpenseDetailDto(
                Guid.CreateVersion7(),
                new DateOnly(2026, 12, 2),
                "Sin categoría",
                "Escalera",
                null,
                null,
                150m),
        ];

        var vm = new MonthlyProfitReportViewModel(new GetMonthlyProfitHandler(repo), new GetMonthlyExpenseDetailsHandler(repo));
        await vm.LoadAsync();

        await vm.OpenExpenseDetailAsync(vm.VisibleRows[0]);

        Assert.True(vm.IsExpenseDetailOpen);
        Assert.Equal("Desglose de gastos · 2026-12", vm.ExpenseDetailTitle);
        Assert.Equal("2 gastos registrados en el mes", vm.ExpenseDetailCountText);
        Assert.Equal("$1,150.00", vm.ExpenseDetailTotalText);
        Assert.Equal(2, vm.ExpenseDetails.Count);
        Assert.Equal("Renta local", vm.ExpenseDetails[0].Concept);
        Assert.Equal("Rosa", vm.ExpenseDetails[0].UserDisplay);
        Assert.Equal("—", vm.ExpenseDetails[1].UserDisplay);

        vm.CloseExpenseDetailCommand.Execute(null);
        Assert.False(vm.IsExpenseDetailOpen);
        Assert.Empty(vm.ExpenseDetails);
    }

    [Fact]
    public async Task ViewShrinkagesCommand_OpensBreakdownModalAndFormatsShrinkagesTotal()
    {
        var repo = new FakeMonthlyProfitRepository();
        var rows = new List<MonthlyProfitRowDto>
        {
            new(2026, 12, "2026-12", 2000m, 1000m, 200m, 1, 0m, 1000m, 650m, 10, 0, 150m, 2, 1),
        };
        repo.Result = new MonthlyProfitResultDto(
            rows,
            new MonthlyProfitSummaryDto(1, 2000m, 1000m, 200m, 0m, 650m, 0, 150m, 1));

        repo.ShrinkageDetails[(2026, 12)] =
        [
            new MonthlyShrinkageDetailDto(
                Guid.CreateVersion7(),
                "#M00002",
                new DateTimeOffset(2026, 12, 10, 16, 0, 0, TimeSpan.Zero),
                "Yogurt caducado",
                "Rosa",
                2,
                3m,
                150m,
                1),
        ];

        var vm = new MonthlyProfitReportViewModel(
            new GetMonthlyProfitHandler(repo),
            new GetMonthlyExpenseDetailsHandler(repo),
            new GetMonthlyShrinkageDetailsHandler(repo));
        await vm.LoadAsync();

        Assert.Equal("$150.00", vm.TotalShrinkagesText);
        Assert.Equal("$150.00", vm.VisibleRows[0].ShrinkagesText);
        Assert.True(vm.VisibleRows[0].HasItemsWithoutCost);

        await vm.OpenShrinkageDetailAsync(vm.VisibleRows[0]);

        Assert.True(vm.IsShrinkageDetailOpen);
        Assert.Equal("Desglose de mermas · 2026-12", vm.ShrinkageDetailTitle);
        Assert.Equal("1 merma concluida en el mes", vm.ShrinkageDetailCountText);
        Assert.Equal("$150.00", vm.ShrinkageDetailTotalText);
        var item = Assert.Single(vm.ShrinkageDetails);
        Assert.Equal("#M00002", item.FolioDisplay);
        Assert.Equal("Rosa", item.UserDisplay);
        Assert.True(item.HasMissingCost);

        vm.CloseShrinkageDetailCommand.Execute(null);
        Assert.False(vm.IsShrinkageDetailOpen);
        Assert.Empty(vm.ShrinkageDetails);
    }
}
