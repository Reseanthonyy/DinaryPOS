using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Desktop.Controls;

public sealed record PageSizeOption(int? PageSize, string Label)
{
    public static IReadOnlyList<PageSizeOption> DefaultOptions { get; } =
    [
        new(10, "10"),
        new(25, "25"),
        new(50, "50"),
        new(100, "100"),
        new(null, "Todos"),
    ];

    public override string ToString() => Label;
}

public sealed record PageNumberButtonViewModel(
    int? PageNumber,
    string Label,
    bool IsCurrent,
    bool IsEllipsis);

public sealed partial class PaginationStateViewModel : ObservableObject
{
    private readonly Action _onPageChanged;
    private bool _suppressNotify;

    [ObservableProperty]
    private PageSizeOption _selectedPageSizeOption;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _totalPages = 1;

    [ObservableProperty]
    private string _rangeSummaryText = "Mostrando 0 de 0";

    [ObservableProperty]
    private bool _canGoPrevious;

    [ObservableProperty]
    private bool _canGoNext;

    [ObservableProperty]
    private IReadOnlyList<PageNumberButtonViewModel> _pageButtons = [];

    public PaginationStateViewModel(Action onPageChanged, int defaultPageSize = 25)
    {
        _onPageChanged = onPageChanged;
        PageSizeOptions = PageSizeOption.DefaultOptions;
        _selectedPageSizeOption = PageSizeOptions.FirstOrDefault(o => o.PageSize == defaultPageSize)
            ?? PageSizeOptions[1];
    }

    public IReadOnlyList<PageSizeOption> PageSizeOptions { get; }

    public PageRequest ToPageRequest(
        string? sortBy = null,
        SortDirection sortDirection = SortDirection.Ascending)
        => new(
            PageNumber: Math.Max(1, CurrentPage),
            PageSize: SelectedPageSizeOption.PageSize,
            SortBy: sortBy,
            SortDirection: sortDirection);

    public void ResetToFirstPage(bool notify = false)
    {
        _suppressNotify = true;
        try
        {
            CurrentPage = 1;
        }
        finally
        {
            _suppressNotify = false;
        }

        if (notify)
        {
            _onPageChanged();
        }
    }

    public void UpdateTotals(int totalCount, int currentPage)
    {
        _suppressNotify = true;
        try
        {
            var safeTotal = Math.Max(0, totalCount);
            var pageSize = SelectedPageSizeOption.PageSize;
            var computedTotalPages = pageSize is > 0 && safeTotal > 0
                ? (int)Math.Ceiling(safeTotal / (double)pageSize.Value)
                : 1;
            var safePage = Math.Clamp(currentPage, 1, computedTotalPages);

            TotalCount = safeTotal;
            TotalPages = computedTotalPages;
            CurrentPage = safePage;
            CanGoPrevious = safePage > 1;
            CanGoNext = safePage < computedTotalPages;

            if (safeTotal == 0)
            {
                RangeSummaryText = "Mostrando 0 de 0";
            }
            else
            {
                var first = pageSize is > 0 ? ((safePage - 1) * pageSize.Value) + 1 : 1;
                var last = pageSize is > 0 ? Math.Min(safePage * pageSize.Value, safeTotal) : safeTotal;
                RangeSummaryText = $"Mostrando {first:N0}–{last:N0} de {safeTotal:N0}";
            }

            PageButtons = BuildPageButtons(safePage, computedTotalPages);
        }
        finally
        {
            _suppressNotify = false;
        }
    }

    partial void OnSelectedPageSizeOptionChanged(PageSizeOption value)
    {
        if (_suppressNotify)
        {
            return;
        }

        CurrentPage = 1;
        _onPageChanged();
    }

    [RelayCommand]
    private void PreviousPage()
    {
        if (CurrentPage <= 1)
        {
            return;
        }

        CurrentPage--;
        _onPageChanged();
    }

    [RelayCommand]
    private void NextPage()
    {
        if (CurrentPage >= TotalPages)
        {
            return;
        }

        CurrentPage++;
        _onPageChanged();
    }

    [RelayCommand]
    private void GoToPage(int? pageNumber)
    {
        if (!pageNumber.HasValue || pageNumber.Value < 1 || pageNumber.Value > TotalPages || pageNumber.Value == CurrentPage)
        {
            return;
        }

        CurrentPage = pageNumber.Value;
        _onPageChanged();
    }

    private static List<PageNumberButtonViewModel> BuildPageButtons(int currentPage, int totalPages)
    {
        if (totalPages <= 1)
        {
            return [new PageNumberButtonViewModel(1, "1", IsCurrent: true, IsEllipsis: false)];
        }

        var list = new List<PageNumberButtonViewModel>();

        void AddPage(int p) =>
            list.Add(new PageNumberButtonViewModel(p, p.ToString(System.Globalization.CultureInfo.InvariantCulture), p == currentPage, false));

        void AddEllipsis() =>
            list.Add(new PageNumberButtonViewModel(null, "…", false, true));

        if (totalPages <= 7)
        {
            for (var p = 1; p <= totalPages; p++)
            {
                AddPage(p);
            }

            return list;
        }

        if (currentPage <= 4)
        {
            for (var p = 1; p <= 5; p++)
            {
                AddPage(p);
            }

            AddEllipsis();
            AddPage(totalPages);
            return list;
        }

        if (currentPage >= totalPages - 3)
        {
            AddPage(1);
            AddEllipsis();
            for (var p = totalPages - 4; p <= totalPages; p++)
            {
                AddPage(p);
            }

            return list;
        }

        AddPage(1);
        AddEllipsis();
        AddPage(currentPage - 1);
        AddPage(currentPage);
        AddPage(currentPage + 1);
        AddEllipsis();
        AddPage(totalPages);
        return list;
    }
}
