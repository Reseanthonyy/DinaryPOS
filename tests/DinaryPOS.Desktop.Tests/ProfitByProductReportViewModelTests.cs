using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Desktop.Features.Reports;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class ProfitByProductReportViewModelTests
{
    private static readonly LookupItemDto SupplierA = new(Guid.CreateVersion7(), "Coca-Cola");
    private static readonly LookupItemDto SupplierB = new(Guid.CreateVersion7(), "Sabritas");
    private static readonly LookupItemDto CategoryA = new(Guid.CreateVersion7(), "Bebidas");
    private static readonly LookupItemDto CategoryB = new(Guid.CreateVersion7(), "Botanas");

    [Fact]
    public async Task LoadAndFilters_ShouldDefaultToTodayProfitDescPopulateLookupsFormatRowsAndPaginate()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
        var repo = new FakeProfitByProductRepository();
        var invRepo = new FakeInventoryRepository
        {
            Lookups = new([], [CategoryA, CategoryB], [SupplierA, SupplierB], []),
        };

        // Seed 28 products including negative profit and null cost
        repo.Rows.Add(new ProfitByProductRowDto(
            Guid.CreateVersion7(), "750999", "Bolsa sin costo", "pz", true, null, null, null, null,
            3m, 15m, 0m, 15m, null, null, 1));
        repo.Rows.Add(new ProfitByProductRowDto(
            Guid.CreateVersion7(), "750888", "Liquidación", "kg", false, SupplierB.Id, SupplierB.Name, CategoryB.Id, CategoryB.Name,
            2m, 40m, 0m, 40m, 50m, -10m, 0));

        for (var i = 1; i <= 26; i++)
        {
            repo.Rows.Add(new ProfitByProductRowDto(
                Guid.CreateVersion7(),
                $"750{i:D4}",
                $"Producto {i:D2}",
                "pz",
                true,
                SupplierA.Id,
                SupplierA.Name,
                CategoryA.Id,
                CategoryA.Name,
                i,
                i * 20m,
                i * 3.20m,
                i * 23.20m,
                i * 10m,
                i * 10m,
                0));
        }

        var vm = new ProfitByProductReportViewModel(
            new GetProfitByProductHandler(repo),
            new GetInventoryLookupsHandler(invRepo),
            clock);

        Assert.True(vm.IsTodaySelected);
        Assert.Equal("Ganancia ▼", vm.ProfitHeader);

        await vm.RefreshAllAsync();

        // Lookup dropdowns include Todos + Sin + catalog items
        Assert.Equal(4, vm.SupplierFilterOptions.Count);
        Assert.Equal(4, vm.CategoryFilterOptions.Count);

        // Page 1 shows rows 1..25 ordered by Profit DESC (260 -> 20)
        Assert.Equal(28, vm.ProductsCount);
        Assert.Equal(25, vm.Rows.Count);
        Assert.Equal(28, vm.Pagination.TotalCount);
        Assert.Equal(2, vm.Pagination.TotalPages);
        Assert.Equal(1, vm.Rows[0].RowNumber);
        Assert.Equal("Producto 26", vm.Rows[0].ProductName);
        Assert.Equal("$260.00", vm.Rows[0].ProfitText);

        // Page 2 shows rows 26..28 (Producto 01, Liquidación -$10, Bolsa sin costo — at end)
        vm.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(2, vm.Pagination.CurrentPage);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal(26, vm.Rows[0].RowNumber);
        Assert.Equal(27, vm.Rows[1].RowNumber);
        Assert.True(vm.Rows[1].IsInactive);
        Assert.True(vm.Rows[1].IsProfitNegative);
        Assert.Equal("-$10.00", vm.Rows[1].ProfitText);
        Assert.Equal(28, vm.Rows[2].RowNumber);
        Assert.False(vm.Rows[2].HasCost);
        Assert.Equal("—", vm.Rows[2].CostText);
        Assert.False(vm.Rows[2].HasProfit);
        Assert.Equal("—", vm.Rows[2].ProfitText);

        // Sort switch to text column ("product") defaults ascending & resets to page 1
        vm.SortByCommand.Execute("product");
        await Task.Delay(50);
        Assert.Equal(1, vm.Pagination.CurrentPage);
        Assert.Equal("Producto ▲", vm.ProductHeader);
        Assert.Equal("Bolsa sin costo", vm.Rows[0].ProductName);

        // Switch date preset to week & month updates Filter boundaries
        vm.SetDatePresetCommand.Execute("week");
        await Task.Delay(50);
        Assert.True(vm.IsWeekSelected);
        Assert.NotNull(repo.LastFilter?.FromUtc);

        vm.SetDatePresetCommand.Execute("year");
        await Task.Delay(50);
        Assert.True(vm.IsYearSelected);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), repo.LastFilter?.FromUtc);
        Assert.Null(repo.LastFilter?.ToUtc);

        vm.SetDatePresetCommand.Execute("all");
        await Task.Delay(50);
        Assert.True(vm.IsAllSelected);
        Assert.Null(repo.LastFilter?.FromUtc);
        Assert.Null(repo.LastFilter?.ToUtc);

        // Supplier filter "Sin proveedor" narrows to Bolsa sin costo
        vm.SelectedSupplierFilter = vm.SupplierFilterOptions.First(o => o.OnlyWithout);
        await Task.Delay(50);
        Assert.Equal("Bolsa sin costo", Assert.Single(vm.Rows).ProductName);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
