using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed record LookupFilterOption(Guid? Id, bool OnlyWithout, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class ProfitByProductReportViewModel : PageViewModelBase
{
    private static readonly LookupFilterOption AllSuppliersOption = new(null, false, "Todos los proveedores");
    private static readonly LookupFilterOption WithoutSupplierOption = new(null, true, "Sin proveedor");
    private static readonly LookupFilterOption AllCategoriesOption = new(null, false, "Todas las categorías");
    private static readonly LookupFilterOption WithoutCategoryOption = new(null, true, "Sin categoría");

    private readonly GetProfitByProductHandler _handler;
    private readonly GetInventoryLookupsHandler? _getLookups;
    private readonly TimeProvider _timeProvider;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private bool _suppressFilterReload;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private LookupFilterOption? _selectedSupplierFilter = AllSuppliersOption;

    [ObservableProperty]
    private LookupFilterOption? _selectedCategoryFilter = AllCategoriesOption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsYearSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private string _datePreset = "today";

    [ObservableProperty]
    private DateTime? _customFromDate = DateTime.Today;

    [ObservableProperty]
    private DateTime? _customToDate = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BarcodeHeader))]
    [NotifyPropertyChangedFor(nameof(ProductHeader))]
    [NotifyPropertyChangedFor(nameof(SupplierHeader))]
    [NotifyPropertyChangedFor(nameof(CategoryHeader))]
    [NotifyPropertyChangedFor(nameof(UnitsHeader))]
    [NotifyPropertyChangedFor(nameof(SalesHeader))]
    [NotifyPropertyChangedFor(nameof(CostHeader))]
    [NotifyPropertyChangedFor(nameof(TaxHeader))]
    [NotifyPropertyChangedFor(nameof(ProfitHeader))]
    private string _sortColumn = "profit";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BarcodeHeader))]
    [NotifyPropertyChangedFor(nameof(ProductHeader))]
    [NotifyPropertyChangedFor(nameof(SupplierHeader))]
    [NotifyPropertyChangedFor(nameof(CategoryHeader))]
    [NotifyPropertyChangedFor(nameof(UnitsHeader))]
    [NotifyPropertyChangedFor(nameof(SalesHeader))]
    [NotifyPropertyChangedFor(nameof(CostHeader))]
    [NotifyPropertyChangedFor(nameof(TaxHeader))]
    [NotifyPropertyChangedFor(nameof(ProfitHeader))]
    private bool _isSortAscending;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _productsCount;

    [ObservableProperty]
    private string _totalUnitsText = "0";

    [ObservableProperty]
    private string _totalSalesText = "$0.00";

    [ObservableProperty]
    private string _totalCostText = "$0.00";

    [ObservableProperty]
    private bool _hasTaxSummary;

    [ObservableProperty]
    private string _totalTaxText = "$0.00";

    [ObservableProperty]
    private string _totalProfitText = "$0.00";

    [ObservableProperty]
    private bool _isTotalProfitNegative;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItemsWithoutCost))]
    private string? _itemsWithoutCostNote;

    public ProfitByProductReportViewModel(
        GetProfitByProductHandler handler,
        GetInventoryLookupsHandler? getLookups = null,
        TimeProvider? timeProvider = null)
    {
        _handler = handler;
        _getLookups = getLookups;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "reports-profit-by-product";

    public override string Title => "Ganancias por producto";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;

    public override string StatusLabel => "Activo";

    public ObservableCollection<ProfitByProductRowViewModel> Rows { get; } = [];

    public ObservableCollection<LookupFilterOption> SupplierFilterOptions { get; } =
        [AllSuppliersOption, WithoutSupplierOption];

    public ObservableCollection<LookupFilterOption> CategoryFilterOptions { get; } =
        [AllCategoriesOption, WithoutCategoryOption];

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsYearSelected => DatePreset == "year";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public bool HasRows => Rows.Count > 0;

    public bool IsEmpty => !IsLoading && Rows.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public string BarcodeHeader => FormatHeader("Código", "barcode");

    public string ProductHeader => FormatHeader("Producto", "product");

    public string SupplierHeader => FormatHeader("Proveedor", "supplier");

    public string CategoryHeader => FormatHeader("Categoría", "category");

    public string UnitsHeader => FormatHeader("Vendidos", "units");

    public string SalesHeader => FormatHeader("Venta", "sales");

    public string CostHeader => FormatHeader("Costo", "cost");

    public string TaxHeader => FormatHeader("IVA", "tax");

    public string ProfitHeader => FormatHeader("Ganancia", "profit");

    public override void OnNavigatedTo()
    {
        _ = RefreshAllAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnSelectedSupplierFilterChanged(LookupFilterOption? value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = LoadAsync();
        }
    }

    partial void OnSelectedCategoryFilterChanged(LookupFilterOption? value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = LoadAsync();
        }
    }

    partial void OnCustomFromDateChanged(DateTime? value)
    {
        if (IsCustomSelected)
        {
            Pagination.ResetToFirstPage();
            _ = LoadAsync();
        }
    }

    partial void OnCustomToDateChanged(DateTime? value)
    {
        if (IsCustomSelected)
        {
            Pagination.ResetToFirstPage();
            _ = LoadAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        DatePreset = preset;
        Pagination.ResetToFirstPage();
        _ = LoadAsync();
    }

    [RelayCommand]
    private void SortBy(string column)
    {
        if (SortColumn == column)
        {
            IsSortAscending = !IsSortAscending;
        }
        else
        {
            SortColumn = column;
            IsSortAscending = column is "barcode" or "product" or "supplier" or "category";
        }

        Pagination.ResetToFirstPage();
        _ = LoadAsync();
    }

    public async Task RefreshAllAsync()
    {
        await LoadLookupFiltersAsync();
        await LoadAsync();
    }

    private async Task LoadLookupFiltersAsync()
    {
        if (_getLookups is null)
        {
            return;
        }

        var lookups = await _getLookups.HandleAsync();
        var prevSupplier = SelectedSupplierFilter;
        var prevCategory = SelectedCategoryFilter;

        _suppressFilterReload = true;
        try
        {
            SupplierFilterOptions.Clear();
            SupplierFilterOptions.Add(AllSuppliersOption);
            SupplierFilterOptions.Add(WithoutSupplierOption);
            foreach (var supplier in lookups.Suppliers)
            {
                SupplierFilterOptions.Add(new LookupFilterOption(supplier.Id, false, supplier.Name));
            }

            SelectedSupplierFilter = ResolveSelectedOption(SupplierFilterOptions, prevSupplier, AllSuppliersOption);

            CategoryFilterOptions.Clear();
            CategoryFilterOptions.Add(AllCategoriesOption);
            CategoryFilterOptions.Add(WithoutCategoryOption);
            foreach (var category in lookups.Categories)
            {
                CategoryFilterOptions.Add(new LookupFilterOption(category.Id, false, category.Name));
            }

            SelectedCategoryFilter = ResolveSelectedOption(CategoryFilterOptions, prevCategory, AllCategoriesOption);
        }
        finally
        {
            _suppressFilterReload = false;
        }
    }

    public async Task LoadAsync()
    {
        _searchDebounceCts?.Cancel();
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var (fromUtc, toUtc) = ReportDateRangeHelper.Resolve(_timeProvider.GetLocalNow(), DatePreset, CustomFromDate, CustomToDate);
            var pageRequest = Pagination.ToPageRequest(
                SortColumn,
                IsSortAscending ? SortDirection.Ascending : SortDirection.Descending);

            var supplierFilter = SelectedSupplierFilter ?? AllSuppliersOption;
            var categoryFilter = SelectedCategoryFilter ?? AllCategoriesOption;

            var result = await _handler.HandleAsync(
                new ProfitByProductFilter(
                    SearchText: SearchText,
                    FromUtc: fromUtc,
                    ToUtc: toUtc,
                    SupplierId: supplierFilter.Id,
                    OnlyWithoutSupplier: supplierFilter.OnlyWithout,
                    CategoryId: categoryFilter.Id,
                    OnlyWithoutCategory: categoryFilter.OnlyWithout),
                pageRequest,
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            Pagination.UpdateTotals(result.TotalCount, result.PageNumber);

            var startRowNumber = result.PageSize is > 0
                ? (result.PageNumber - 1) * result.PageSize.Value
                : 0;

            Rows.Clear();
            for (var i = 0; i < result.Rows.Count; i++)
            {
                Rows.Add(new ProfitByProductRowViewModel(result.Rows[i], startRowNumber + i + 1));
            }

            var summary = result.Summary;
            ProductsCount = summary.ProductsCount;
            TotalUnitsText = summary.TotalUnitsSold.ToString("0.####", CultureInfo.InvariantCulture);
            TotalSalesText = $"${summary.TotalSales.ToString("N2", CultureInfo.InvariantCulture)}";
            TotalCostText = $"${summary.TotalCost.ToString("N2", CultureInfo.InvariantCulture)}";
            HasTaxSummary = summary.TotalTax > 0m;
            TotalTaxText = $"${summary.TotalTax.ToString("N2", CultureInfo.InvariantCulture)}";
            IsTotalProfitNegative = summary.TotalProfit < 0m;
            TotalProfitText = CurrencyFormatting.FormatSignedCurrency(summary.TotalProfit);
            ItemsWithoutCostNote = summary.ItemsWithoutCostCount switch
            {
                0 => null,
                1 => "(1 renglón sin costo)",
                _ => $"({summary.ItemsWithoutCostCount} renglones sin costo)",
            };

            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task DebouncedLoadAsync()
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;

        try
        {
            await Task.Delay(180, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                await LoadAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private string FormatHeader(string label, string columnKey)
        => SortColumn == columnKey
            ? $"{label} {(IsSortAscending ? "▲" : "▼")}"
            : label;

    private static LookupFilterOption ResolveSelectedOption(
        IReadOnlyCollection<LookupFilterOption> options,
        LookupFilterOption? previous,
        LookupFilterOption fallback)
    {
        if (previous is null)
        {
            return fallback;
        }

        if (previous.OnlyWithout)
        {
            return options.FirstOrDefault(o => o.OnlyWithout) ?? fallback;
        }

        if (previous.Id.HasValue)
        {
            return options.FirstOrDefault(o => o.Id == previous.Id.Value) ?? fallback;
        }

        return fallback;
    }
}

public sealed class ProfitByProductRowViewModel
{
    public ProfitByProductRowViewModel(ProfitByProductRowDto dto, int rowNumber)
    {
        Dto = dto;
        RowNumber = rowNumber;
        BarcodeDisplay = string.IsNullOrWhiteSpace(dto.Barcode) ? "—" : dto.Barcode;
        SupplierDisplay = string.IsNullOrWhiteSpace(dto.SupplierName) ? "Sin proveedor" : dto.SupplierName;
        CategoryDisplay = string.IsNullOrWhiteSpace(dto.CategoryName) ? "Sin categoría" : dto.CategoryName;
        UnitsSoldText = $"{dto.UnitsSold.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        SalesText = $"${dto.SalesTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        HasCost = dto.CostOfGoodsSold.HasValue;
        CostText = dto.CostOfGoodsSold.HasValue
            ? $"${dto.CostOfGoodsSold.Value.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        TaxText = $"${dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        HasProfit = dto.Profit.HasValue;
        IsProfitNegative = dto.Profit is < 0m;
        ProfitText = dto.Profit.HasValue
            ? CurrencyFormatting.FormatSignedCurrency(dto.Profit.Value)
            : "—";
        HasPartialItemsWithoutCost = dto.Profit.HasValue && dto.ItemsWithoutCostCount > 0;
        ItemsWithoutCostBadge = dto.ItemsWithoutCostCount == 1
            ? "(1 sin costo)"
            : $"({dto.ItemsWithoutCostCount} sin costo)";
    }

    public ProfitByProductRowDto Dto { get; }

    public int RowNumber { get; }

    public string BarcodeDisplay { get; }

    public string ProductName => Dto.ProductName;

    public bool IsInactive => !Dto.IsProductActive;

    public string SupplierDisplay { get; }

    public string CategoryDisplay { get; }

    public string UnitsSoldText { get; }

    public string SalesText { get; }

    public bool HasCost { get; }

    public string CostText { get; }

    public string TaxText { get; }

    public bool HasProfit { get; }

    public bool IsProfitNegative { get; }

    public string ProfitText { get; }

    public bool HasPartialItemsWithoutCost { get; }

    public string ItemsWithoutCostBadge { get; }
}
