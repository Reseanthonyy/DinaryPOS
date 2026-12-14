using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed partial class MonthlyProfitReportViewModel : PageViewModelBase
{
    private readonly GetMonthlyProfitHandler _handler;
    private readonly GetMonthlyExpenseDetailsHandler _getExpenseDetails;
    private List<MonthlyProfitRowDto> _allRows = [];
    private int _loadVersion;
    private int _detailLoadVersion;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _monthsCount;

    [ObservableProperty]
    private string _totalRevenueText = "$0.00";

    [ObservableProperty]
    private string _totalCostText = "$0.00";

    [ObservableProperty]
    private string _totalExpensesText = "$0.00";

    [ObservableProperty]
    private bool _hasTaxSummary;

    [ObservableProperty]
    private string _totalTaxText = "$0.00";

    [ObservableProperty]
    private string _totalNetProfitText = "$0.00";

    [ObservableProperty]
    private bool _isTotalNetProfitNegative;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItemsWithoutCost))]
    private string? _itemsWithoutCostNote;

    // Expense breakdown modal
    [ObservableProperty]
    private bool _isExpenseDetailOpen;

    [ObservableProperty]
    private bool _isLoadingExpenseDetails;

    [ObservableProperty]
    private string _expenseDetailTitle = string.Empty;

    [ObservableProperty]
    private string _expenseDetailCountText = string.Empty;

    [ObservableProperty]
    private string _expenseDetailTotalText = "$0.00";

    public MonthlyProfitReportViewModel(
        GetMonthlyProfitHandler handler,
        GetMonthlyExpenseDetailsHandler getExpenseDetails)
    {
        _handler = handler;
        _getExpenseDetails = getExpenseDetails;
        Pagination = new PaginationStateViewModel(ApplyPage, defaultPageSize: 25);
    }

    public override string ModuleKey => "reports-profit-monthly";

    public override string Title => "Utilidad mensual";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;

    public override string StatusLabel => "Activo";

    public PaginationStateViewModel Pagination { get; }

    public ObservableCollection<MonthlyProfitRowViewModel> VisibleRows { get; } = [];

    public ObservableCollection<MonthlyExpenseDetailItemViewModel> ExpenseDetails { get; } = [];

    public bool HasRows => VisibleRows.Count > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public bool HasExpenseDetails => ExpenseDetails.Count > 0;

    public bool IsExpenseDetailEmpty => !IsLoadingExpenseDetails && ExpenseDetails.Count == 0;

    public override void OnNavigatedTo() => _ = LoadAsync();

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnIsLoadingExpenseDetailsChanged(bool value) => OnPropertyChanged(nameof(IsExpenseDetailEmpty));

    [RelayCommand]
    private void CloseExpenseDetail()
    {
        _detailLoadVersion++;
        IsExpenseDetailOpen = false;
        IsLoadingExpenseDetails = false;
        ExpenseDetails.Clear();
        OnPropertyChanged(nameof(HasExpenseDetails));
        OnPropertyChanged(nameof(IsExpenseDetailEmpty));
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var result = await _handler.HandleAsync();
            if (version != _loadVersion)
            {
                return;
            }

            _allRows = result.Rows.ToList();
            Pagination.ResetToFirstPage(notify: false);
            ApplyPage();

            var summary = result.Summary;
            MonthsCount = summary.MonthsCount;
            TotalRevenueText = FormatCurrency(summary.RevenueTotal);
            TotalCostText = FormatCurrency(summary.CostOfGoodsSold);
            TotalExpensesText = FormatCurrency(summary.ExpensesTotal);
            HasTaxSummary = summary.TaxTotal > 0m;
            TotalTaxText = FormatCurrency(summary.TaxTotal);
            IsTotalNetProfitNegative = summary.NetProfit < 0m;
            TotalNetProfitText = CurrencyFormatting.FormatSignedCurrency(summary.NetProfit);
            ItemsWithoutCostNote = summary.ItemsWithoutCostCount switch
            {
                0 => null,
                1 => "(1 artículo vendido sin costo excluido de utilidad)",
                _ => $"({summary.ItemsWithoutCostCount} artículos vendidos sin costo excluidos de utilidad)",
            };
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private void ApplyPage()
    {
        var pageSize = Pagination.SelectedPageSizeOption.PageSize;
        var totalCount = _allRows.Count;
        var totalPages = pageSize is > 0 && totalCount > 0
            ? (int)Math.Ceiling(totalCount / (double)pageSize.Value)
            : 1;
        var currentPage = Math.Clamp(Pagination.CurrentPage, 1, totalPages);

        Pagination.UpdateTotals(totalCount, currentPage);

        var skip = pageSize is > 0 ? (currentPage - 1) * pageSize.Value : 0;
        var slice = pageSize is > 0
            ? _allRows.Skip(skip).Take(pageSize.Value).ToList()
            : _allRows;

        VisibleRows.Clear();
        for (var i = 0; i < slice.Count; i++)
        {
            VisibleRows.Add(new MonthlyProfitRowViewModel(
                rowNumber: skip + i + 1,
                dto: slice[i],
                onViewExpenses: row => _ = OpenExpenseDetailAsync(row)));
        }

        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
    }

    public async Task OpenExpenseDetailAsync(MonthlyProfitRowViewModel row)
    {
        var version = ++_detailLoadVersion;
        ExpenseDetailTitle = $"Desglose de gastos · {row.YearMonthLabel}";
        ExpenseDetailCountText = row.Dto.ExpensesCount == 1
            ? "1 gasto registrado en el mes"
            : $"{row.Dto.ExpensesCount} gastos registrados en el mes";
        ExpenseDetailTotalText = row.ExpensesText;
        ExpenseDetails.Clear();
        OnPropertyChanged(nameof(HasExpenseDetails));
        IsLoadingExpenseDetails = true;
        IsExpenseDetailOpen = true;

        try
        {
            var items = await _getExpenseDetails.HandleAsync(row.Dto.Year, row.Dto.Month);
            if (version != _detailLoadVersion)
            {
                return;
            }

            ExpenseDetails.Clear();
            foreach (var item in items)
            {
                ExpenseDetails.Add(new MonthlyExpenseDetailItemViewModel(item));
            }

            ExpenseDetailCountText = items.Count == 1
                ? "1 gasto registrado en el mes"
                : $"{items.Count} gastos registrados en el mes";
            ExpenseDetailTotalText = FormatCurrency(items.Sum(i => i.Amount));
            OnPropertyChanged(nameof(HasExpenseDetails));
        }
        finally
        {
            if (version == _detailLoadVersion)
            {
                IsLoadingExpenseDetails = false;
            }
        }
    }

    private static string FormatCurrency(decimal value)
        => $"${value.ToString("N2", CultureInfo.InvariantCulture)}";
}

public sealed class MonthlyProfitRowViewModel
{
    public MonthlyProfitRowViewModel(
        int rowNumber,
        MonthlyProfitRowDto dto,
        Action<MonthlyProfitRowViewModel> onViewExpenses)
    {
        RowNumber = rowNumber;
        Dto = dto;
        ViewExpensesCommand = new RelayCommand(() => onViewExpenses(this));
    }

    public int RowNumber { get; }

    public MonthlyProfitRowDto Dto { get; }

    public string YearMonthLabel => Dto.YearMonthLabel;

    public bool HasItemsWithoutCost => Dto.ItemsWithoutCostCount > 0;

    public string ItemsWithoutCostBadge => Dto.ItemsWithoutCostCount == 1
        ? "1 sin costo"
        : $"{Dto.ItemsWithoutCostCount} sin costo";

    public string RevenueText => $"${Dto.RevenueTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string CostText => $"${Dto.CostOfGoodsSold.ToString("N2", CultureInfo.InvariantCulture)}";

    public string ExpensesText => $"${Dto.ExpensesTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxText => $"${Dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public bool IsNetProfitNegative => Dto.NetProfit < 0m;

    public string NetProfitText => CurrencyFormatting.FormatSignedCurrency(Dto.NetProfit);

    public IRelayCommand ViewExpensesCommand { get; }
}

public sealed class MonthlyExpenseDetailItemViewModel
{
    public MonthlyExpenseDetailItemViewModel(MonthlyExpenseDetailDto dto)
    {
        DateDisplay = dto.ExpenseDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        CategoryName = dto.CategoryName;
        Concept = dto.Concept;
        Notes = dto.Notes;
        HasNotes = !string.IsNullOrWhiteSpace(dto.Notes);
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        AmountText = $"${dto.Amount.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public string DateDisplay { get; }

    public string CategoryName { get; }

    public string Concept { get; }

    public string? Notes { get; }

    public bool HasNotes { get; }

    public string UserDisplay { get; }

    public string AmountText { get; }
}
