using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed record AbcProductItemViewModel(
    Guid ProductId,
    string Name,
    string MetadataText,
    string UnitsSoldText,
    string SalesSubtotalText,
    string GrossProfitText,
    bool HasGrossProfit,
    string StockText,
    string SharePercentText,
    string CumulativePercentText,
    string AbcClass,
    bool IsClassA,
    bool IsClassB,
    bool IsClassC);

public sealed partial class AbcAnalysisViewModel : BiTableViewModelBase
{
    private readonly GetAbcAnalysisHandler _handler;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is30DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is90DaysSelected))]
    [NotifyPropertyChangedFor(nameof(IsThisYearSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllTimeSelected))]
    private BiPeriod _selectedPeriod = BiPeriod.Last30Days;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGrossProfitMetric))]
    [NotifyPropertyChangedFor(nameof(IsSalesMetric))]
    [NotifyPropertyChangedFor(nameof(ShowMissingCostBanner))]
    private AbcMetric _selectedMetric = AbcMetric.GrossProfit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllClassSelected))]
    [NotifyPropertyChangedFor(nameof(IsClassASelected))]
    [NotifyPropertyChangedFor(nameof(IsClassBSelected))]
    [NotifyPropertyChangedFor(nameof(IsClassCSelected))]
    private AbcClassFilter _selectedClassFilter = AbcClassFilter.All;

    [ObservableProperty]
    private string _allCountText = "0 productos";

    [ObservableProperty]
    private string _allTotalText = "$0.00";

    [ObservableProperty]
    private string _classACountText = "0 productos";

    [ObservableProperty]
    private string _classASummaryText = "0.0% · $0.00";

    [ObservableProperty]
    private string _classBCountText = "0 productos";

    [ObservableProperty]
    private string _classBSummaryText = "0.0% · $0.00";

    [ObservableProperty]
    private string _classCCountText = "0 productos";

    [ObservableProperty]
    private string _classCSummaryText = "0.0% · $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMissingCostBanner))]
    private int _productsWithoutCostCount;

    [ObservableProperty]
    private string _missingCostBannerText = string.Empty;

    public AbcAnalysisViewModel(
        GetAbcAnalysisHandler handler,
        GetInventoryLookupsHandler? getLookups = null)
        : base(getLookups)
    {
        _handler = handler;
    }

    public override string ModuleKey => "business-intelligence";
    public override string Title => "Análisis ABC";
    public override string Subtitle => string.Empty;
    public override string IconData => AppIcons.Reports;

    public ObservableCollection<AbcProductItemViewModel> Items { get; } = [];

    public bool Is30DaysSelected => SelectedPeriod == BiPeriod.Last30Days;
    public bool Is90DaysSelected => SelectedPeriod == BiPeriod.Last90Days;
    public bool IsThisYearSelected => SelectedPeriod == BiPeriod.ThisYear;
    public bool IsAllTimeSelected => SelectedPeriod == BiPeriod.AllTime;

    public bool IsGrossProfitMetric => SelectedMetric == AbcMetric.GrossProfit;
    public bool IsSalesMetric => SelectedMetric == AbcMetric.Sales;

    public bool IsAllClassSelected => SelectedClassFilter == AbcClassFilter.All;
    public bool IsClassASelected => SelectedClassFilter == AbcClassFilter.A;
    public bool IsClassBSelected => SelectedClassFilter == AbcClassFilter.B;
    public bool IsClassCSelected => SelectedClassFilter == AbcClassFilter.C;

    public bool ShowMissingCostBanner => IsGrossProfitMetric && ProductsWithoutCostCount > 0;

    [RelayCommand]
    private void SetPeriod(string periodKey)
    {
        var next = periodKey switch
        {
            "90d" => BiPeriod.Last90Days,
            "year" => BiPeriod.ThisYear,
            "all" => BiPeriod.AllTime,
            _ => BiPeriod.Last30Days,
        };

        if (SelectedPeriod == next)
        {
            return;
        }

        SelectedPeriod = next;
        TriggerReloadFromFirstPage();
    }

    [RelayCommand]
    private void SetMetric(string metricKey)
    {
        var next = metricKey == "sales" ? AbcMetric.Sales : AbcMetric.GrossProfit;
        if (SelectedMetric == next)
        {
            return;
        }

        SelectedMetric = next;
        TriggerReloadFromFirstPage();
    }

    [RelayCommand]
    private void SetClassFilter(string classKey)
    {
        var next = classKey switch
        {
            "A" => AbcClassFilter.A,
            "B" => AbcClassFilter.B,
            "C" => AbcClassFilter.C,
            _ => AbcClassFilter.All,
        };

        if (SelectedClassFilter == next)
        {
            return;
        }

        SelectedClassFilter = next;
        TriggerReloadFromFirstPage();
    }

    protected override async Task FetchDataAsync(CancellationToken cancellationToken)
    {
        var pageRequest = Pagination.ToPageRequest();
        var filter = new AbcAnalysisFilter(
            Period: SelectedPeriod,
            Metric: SelectedMetric,
            ClassFilter: SelectedClassFilter,
            SupplierId: SelectedSupplierFilter?.Id,
            OnlyWithoutSupplier: SelectedSupplierFilter?.OnlyWithout ?? false,
            CategoryId: SelectedCategoryFilter?.Id,
            OnlyWithoutCategory: SelectedCategoryFilter?.OnlyWithout ?? false,
            SearchText: SearchText);

        var result = await _handler.HandleAsync(filter, pageRequest, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        Items.Clear();
        foreach (var dto in result.Items)
        {
            var metaParts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(dto.Barcode))
            {
                metaParts.Add(dto.Barcode);
            }
            if (!string.IsNullOrWhiteSpace(dto.CategoryName))
            {
                metaParts.Add(dto.CategoryName);
            }
            if (!string.IsNullOrWhiteSpace(dto.SupplierName))
            {
                metaParts.Add(dto.SupplierName);
            }

            Items.Add(new AbcProductItemViewModel(
                ProductId: dto.ProductId,
                Name: dto.Name,
                MetadataText: metaParts.Count > 0 ? string.Join(" · ", metaParts) : "Sin clasificar",
                UnitsSoldText: FormatQuantity(dto.UnitsSold, dto.UnitSymbol),
                SalesSubtotalText: FormatCurrency(dto.SalesSubtotal),
                GrossProfitText: dto.GrossProfit.HasValue ? FormatCurrency(dto.GrossProfit.Value) : "Sin costo",
                HasGrossProfit: dto.GrossProfit.HasValue,
                StockText: FormatQuantity(dto.CurrentStock, dto.UnitSymbol),
                SharePercentText: $"{dto.SharePercent.ToString("0.0", EsMxCulture)}%",
                CumulativePercentText: $"{dto.CumulativePercent.ToString("0.0", EsMxCulture)}%",
                AbcClass: dto.AbcClass,
                IsClassA: dto.AbcClass == "A",
                IsClassB: dto.AbcClass == "B",
                IsClassC: dto.AbcClass == "C"));
        }

        AllCountText = FormatProductCount(result.TotalProductsCount);
        AllTotalText = FormatCurrency(result.TotalMetricValue);
        ClassACountText = FormatProductCount(result.ClassA.Count);
        ClassASummaryText = $"{result.ClassA.SharePercent.ToString("0.0", EsMxCulture)}% · {FormatCurrency(result.ClassA.MetricTotal)}";
        ClassBCountText = FormatProductCount(result.ClassB.Count);
        ClassBSummaryText = $"{result.ClassB.SharePercent.ToString("0.0", EsMxCulture)}% · {FormatCurrency(result.ClassB.MetricTotal)}";
        ClassCCountText = FormatProductCount(result.ClassC.Count);
        ClassCSummaryText = $"{result.ClassC.SharePercent.ToString("0.0", EsMxCulture)}% · {FormatCurrency(result.ClassC.MetricTotal)}";

        ProductsWithoutCostCount = result.ProductsWithoutCostCount;
        MissingCostBannerText = result.ProductsWithoutCostCount == 1
            ? "1 producto vendido en el periodo no tiene costo registrado; aparece en Clase C."
            : $"{result.ProductsWithoutCostCount:N0} productos vendidos en el periodo no tienen costo registrado; aparecen en Clase C.";

        Pagination.UpdateTotals(result.TotalCount, pageRequest.NormalizedPageNumber);
        IsEmpty = result.TotalCount == 0;
        HasItems = result.TotalCount > 0;
    }

    private static string FormatProductCount(int count)
        => count == 1 ? "1 producto" : $"{count:N0} productos";
}
