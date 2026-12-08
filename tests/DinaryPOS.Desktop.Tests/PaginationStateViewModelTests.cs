using DinaryPOS.Desktop.Controls;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class PaginationStateViewModelTests
{
    [Fact]
    public void UpdateTotals_ShouldFormatRangeAndEllipsisPageButtonsCorrectly()
    {
        var notifications = 0;
        var vm = new PaginationStateViewModel(() => notifications++);

        Assert.Equal(25, vm.SelectedPageSizeOption.PageSize);

        // 4,250 items / 25 per page = 170 pages
        vm.UpdateTotals(totalCount: 4250, currentPage: 1);
        Assert.Equal(170, vm.TotalPages);
        Assert.Equal("Mostrando 1–25 de 4,250", vm.RangeSummaryText);
        Assert.False(vm.CanGoPrevious);
        Assert.True(vm.CanGoNext);
        Assert.Equal(
            ["1", "2", "3", "4", "5", "…", "170"],
            vm.PageButtons.Select(b => b.Label).ToArray());

        // Clicking page 2 increments CurrentPage and triggers callback
        vm.GoToPageCommand.Execute(2);
        Assert.Equal(2, vm.CurrentPage);
        Assert.Equal(1, notifications);

        vm.UpdateTotals(totalCount: 4250, currentPage: 2);
        Assert.Equal("Mostrando 26–50 de 4,250", vm.RangeSummaryText);
        Assert.True(vm.CanGoPrevious);
        Assert.True(vm.CanGoNext);

        // Middle page shows dual ellipsis: 1 … 49 50 51 … 170
        vm.UpdateTotals(totalCount: 4250, currentPage: 50);
        Assert.Equal(
            ["1", "…", "49", "50", "51", "…", "170"],
            vm.PageButtons.Select(b => b.Label).ToArray());

        // Tail page shows 1 … 166 167 168 169 170
        vm.UpdateTotals(totalCount: 4250, currentPage: 170);
        Assert.False(vm.CanGoNext);
        Assert.Equal(
            ["1", "…", "166", "167", "168", "169", "170"],
            vm.PageButtons.Select(b => b.Label).ToArray());
    }

    [Fact]
    public void ChangingPageSize_ShouldResetToFirstPageAndSupportAllOption()
    {
        var notifications = 0;
        var vm = new PaginationStateViewModel(() => notifications++);
        vm.UpdateTotals(totalCount: 200, currentPage: 4);

        // Select "Todos" (null PageSize)
        var allOption = vm.PageSizeOptions.Single(o => o.PageSize is null);
        vm.SelectedPageSizeOption = allOption;

        Assert.Equal(1, vm.CurrentPage);
        Assert.Equal(1, notifications);

        vm.UpdateTotals(totalCount: 200, currentPage: vm.CurrentPage);
        Assert.Equal(1, vm.TotalPages);
        Assert.Equal("Mostrando 1–200 de 200", vm.RangeSummaryText);
        Assert.False(vm.CanGoPrevious);
        Assert.False(vm.CanGoNext);
    }
}
