using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed partial class MonthlyProfitReportViewModel : PageViewModelBase
{
    private readonly GetMonthlyProfitHandler _handler;
    private readonly GetMonthlyExpenseDetailsHandler _getExpenseDetails;
    private readonly GetMonthlyShrinkageDetailsHandler? _getShrinkageDetails;
    private List<MonthlyProfitRowDto> _allRows = [];
    private int _loadVersion;
    private int _detailLoadVersion;
    private int _shrinkageDetailLoadVersion;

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
    private string _totalShrinkagesText = "$0.00";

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

    // Shrinkage breakdown modal
    [ObservableProperty]
    private bool _isShrinkageDetailOpen;

    [ObservableProperty]
    private bool _isLoadingShrinkageDetails;

    [ObservableProperty]
    private string _shrinkageDetailTitle = string.Empty;

    [ObservableProperty]
    private string _shrinkageDetailCountText = string.Empty;

    [ObservableProperty]
    private string _shrinkageDetailTotalText = "$0.00";

    public MonthlyProfitReportViewModel(
        GetMonthlyProfitHandler handler,
        GetMonthlyExpenseDetailsHandler getExpenseDetails,
        GetMonthlyShrinkageDetailsHandler? getShrinkageDetails = null)
    {
        _handler = handler;
        _getExpenseDetails = getExpenseDetails;
        _getShrinkageDetails = getShrinkageDetails;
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

    public ObservableCollection<MonthlyShrinkageDetailItemViewModel> ShrinkageDetails { get; } = [];

    public bool HasRows => VisibleRows.Count > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public bool HasExpenseDetails => ExpenseDetails.Count > 0;

    public bool IsExpenseDetailEmpty => !IsLoadingExpenseDetails && ExpenseDetails.Count == 0;

    public bool HasShrinkageDetails => ShrinkageDetails.Count > 0;

    public bool IsShrinkageDetailEmpty => !IsLoadingShrinkageDetails && ShrinkageDetails.Count == 0;

    public override void OnNavigatedTo() => _ = LoadAsync();

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnIsLoadingExpenseDetailsChanged(bool value) => OnPropertyChanged(nameof(IsExpenseDetailEmpty));

    partial void OnIsLoadingShrinkageDetailsChanged(bool value) => OnPropertyChanged(nameof(IsShrinkageDetailEmpty));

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

    [RelayCommand]
    private void CloseShrinkageDetail()
    {
        _shrinkageDetailLoadVersion++;
        IsShrinkageDetailOpen = false;
        IsLoadingShrinkageDetails = false;
        ShrinkageDetails.Clear();
        OnPropertyChanged(nameof(HasShrinkageDetails));
        OnPropertyChanged(nameof(IsShrinkageDetailEmpty));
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
            TotalShrinkagesText = FormatCurrency(summary.ShrinkagesTotal);
            HasTaxSummary = summary.TaxTotal > 0m;
            TotalTaxText = FormatCurrency(summary.TaxTotal);
            IsTotalNetProfitNegative = summary.NetProfit < 0m;
            TotalNetProfitText = CurrencyFormatting.FormatSignedCurrency(summary.NetProfit);
            ItemsWithoutCostNote = BuildItemsWithoutCostNote(
                summary.ItemsWithoutCostCount,
                summary.ShrinkageItemsWithoutCostCount);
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
                onViewExpenses: row => _ = OpenExpenseDetailAsync(row),
                onViewShrinkages: row => _ = OpenShrinkageDetailAsync(row)));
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

    public async Task OpenShrinkageDetailAsync(MonthlyProfitRowViewModel row)
    {
        var version = ++_shrinkageDetailLoadVersion;
        ShrinkageDetailTitle = $"Desglose de mermas · {row.YearMonthLabel}";
        ShrinkageDetailCountText = row.Dto.ShrinkagesCount == 1
            ? "1 merma concluida en el mes"
            : $"{row.Dto.ShrinkagesCount} mermas concluidas en el mes";
        ShrinkageDetailTotalText = row.ShrinkagesText;
        ShrinkageDetails.Clear();
        OnPropertyChanged(nameof(HasShrinkageDetails));
        IsLoadingShrinkageDetails = true;
        IsShrinkageDetailOpen = true;

        try
        {
            var items = _getShrinkageDetails is null
                ? []
                : await _getShrinkageDetails.HandleAsync(row.Dto.Year, row.Dto.Month);
            if (version != _shrinkageDetailLoadVersion)
            {
                return;
            }

            ShrinkageDetails.Clear();
            foreach (var item in items)
            {
                ShrinkageDetails.Add(new MonthlyShrinkageDetailItemViewModel(item));
            }

            ShrinkageDetailCountText = items.Count == 1
                ? "1 merma concluida en el mes"
                : $"{items.Count} mermas concluidas en el mes";
            ShrinkageDetailTotalText = FormatCurrency(items.Sum(i => i.TotalCost));
            OnPropertyChanged(nameof(HasShrinkageDetails));
        }
        finally
        {
            if (version == _shrinkageDetailLoadVersion)
            {
                IsLoadingShrinkageDetails = false;
            }
        }
    }

    private static string? BuildItemsWithoutCostNote(int salesWithoutCost, int shrinkageWithoutCost)
    {
        var parts = new List<string>(2);
        if (salesWithoutCost > 0)
        {
            parts.Add(salesWithoutCost == 1
                ? "1 artículo vendido sin costo excluido de utilidad"
                : $"{salesWithoutCost} artículos vendidos sin costo excluidos de utilidad");
        }

        if (shrinkageWithoutCost > 0)
        {
            parts.Add(shrinkageWithoutCost == 1
                ? "1 partida de merma sin costo ($0.00)"
                : $"{shrinkageWithoutCost} partidas de merma sin costo ($0.00)");
        }

        return parts.Count > 0 ? $"({string.Join(" · ", parts)})" : null;
    }

    private static string FormatCurrency(decimal value)
        => $"${value.ToString("N2", CultureInfo.InvariantCulture)}";
}

public sealed class MonthlyProfitRowViewModel
{
    public MonthlyProfitRowViewModel(
        int rowNumber,
        MonthlyProfitRowDto dto,
        Action<MonthlyProfitRowViewModel> onViewExpenses,
        Action<MonthlyProfitRowViewModel>? onViewShrinkages = null)
    {
        RowNumber = rowNumber;
        Dto = dto;
        ViewExpensesCommand = new RelayCommand(() => onViewExpenses(this));
        ViewShrinkagesCommand = new RelayCommand(() => onViewShrinkages?.Invoke(this));
    }

    public int RowNumber { get; }

    public MonthlyProfitRowDto Dto { get; }

    public string YearMonthLabel => Dto.YearMonthLabel;

    public bool HasItemsWithoutCost => Dto.ItemsWithoutCostCount > 0 || Dto.ShrinkageItemsWithoutCostCount > 0;

    public string ItemsWithoutCostBadge
    {
        get
        {
            var total = Dto.ItemsWithoutCostCount + Dto.ShrinkageItemsWithoutCostCount;
            return total == 1 ? "1 sin costo" : $"{total} sin costo";
        }
    }

    public string RevenueText => $"${Dto.RevenueTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string CostText => $"${Dto.CostOfGoodsSold.ToString("N2", CultureInfo.InvariantCulture)}";

    public string ExpensesText => $"${Dto.ExpensesTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string ShrinkagesText => $"${Dto.ShrinkagesTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxText => $"${Dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public bool IsNetProfitNegative => Dto.NetProfit < 0m;

    public string NetProfitText => CurrencyFormatting.FormatSignedCurrency(Dto.NetProfit);

    public IRelayCommand ViewExpensesCommand { get; }

    public IRelayCommand ViewShrinkagesCommand { get; }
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

public sealed class MonthlyShrinkageDetailItemViewModel
{
    public MonthlyShrinkageDetailItemViewModel(MonthlyShrinkageDetailDto dto)
    {
        var localDate = dto.CompletedAtUtc.ToLocalTime();
        FolioDisplay = dto.FolioDisplay;
        DateDisplay = localDate.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        NotesDisplay = string.IsNullOrWhiteSpace(dto.Notes) ? "—" : dto.Notes;
        var itemWord = dto.ItemsCount == 1 ? "producto" : "productos";
        ItemsSummaryText = $"{dto.ItemsCount} {itemWord} · {dto.TotalUnits.ToString("0.##", CultureInfo.InvariantCulture)} uds.";
        HasMissingCost = dto.ItemsWithoutCostCount > 0;
        MissingCostBadge = dto.ItemsWithoutCostCount == 1
            ? "1 sin costo"
            : $"{dto.ItemsWithoutCostCount} sin costo";
        TotalCostText = $"${dto.TotalCost.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public string FolioDisplay { get; }

    public string DateDisplay { get; }

    public string UserDisplay { get; }

    public string NotesDisplay { get; }

    public string ItemsSummaryText { get; }

    public bool HasMissingCost { get; }

    public string MissingCostBadge { get; }

    public string TotalCostText { get; }
}
