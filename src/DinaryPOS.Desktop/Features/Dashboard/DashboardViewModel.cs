using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Services;
using LiveChartsCore;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Painting;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DinaryPOS.Desktop.Features.Dashboard;

public sealed partial class DashboardViewModel : PageViewModelBase
{
    private static readonly CultureInfo EsMxCulture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly SKColor CostLightStroke = SKColor.Parse("#D97706");
    private static readonly SKColor CostDarkStroke = SKColor.Parse("#F59E0B");

    private static readonly SKColor AxisLabelLight = SKColor.Parse("#616161");
    private static readonly SKColor AxisLabelDark = SKColor.Parse("#9E9E9E");

    private static readonly SKColor GridSeparatorLight = new(0x00, 0x00, 0x00, 18);
    private static readonly SKColor GridSeparatorDark = new(0xFF, 0xFF, 0xFF, 22);

    private static readonly SKColor TooltipBgLight = SKColor.Parse("#FFFFFF");
    private static readonly SKColor TooltipTextLight = SKColor.Parse("#1F1F1F");
    private static readonly SKColor TooltipBgDark = SKColor.Parse("#2D2D2D");
    private static readonly SKColor TooltipTextDark = SKColor.Parse("#F3F3F3");

    private readonly GetDashboardSummaryHandler _getSummaryHandler;
    private readonly INavigationService _navigationService;
    private readonly IAppThemeService? _themeService;

    private DashboardSummaryDto? _lastSummary;
    private bool _isDarkTheme;
    private long _loadSequence;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    private DashboardPeriod _selectedPeriod = DashboardPeriod.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChartMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsChartWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsChartTodaySelected))]
    private DashboardPeriod _selectedChartPeriod = DashboardPeriod.ThisMonth;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    [ObservableProperty]
    private string _periodRangeLabel = "Cargando información...";

    // KPI 1: Sales
    [ObservableProperty]
    private string _salesCardTitle = "Ventas de hoy";

    [ObservableProperty]
    private string _salesTotalText = "$0.00";

    [ObservableProperty]
    private string _salesSubtext = "0 tickets · Promedio $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSalesTrend))]
    private string? _salesTrendText;

    [ObservableProperty]
    private bool _isSalesTrendPositive;

    [ObservableProperty]
    private bool _isSalesTrendNegative;

    // KPI 2: Gross margin
    [ObservableProperty]
    private string _grossMarginPercentText = "0.0%";

    [ObservableProperty]
    private string _grossProfitSubtext = "Utilidad bruta: $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarginWarning))]
    private string? _marginCostWarningText;

    // KPI 3: Expenses (always current calendar month)
    [ObservableProperty]
    private string _expensesCardTitle = $"Gastos de {EsMxCulture.DateTimeFormat.GetMonthName(DateTime.Now.Month).ToLower(EsMxCulture)}";

    [ObservableProperty]
    private string _expensesTotalText = "$0.00";

    [ObservableProperty]
    private string _expensesSubtext = "0 movimientos";

    // KPI 4: Inventory value
    [ObservableProperty]
    private string _inventoryValueText = "$0.00";

    [ObservableProperty]
    private string _inventorySubtext = "0 productos activos";

    // Chart: Rentabilidad bruta (Ventas vs. Costo de lo vendido)
    [ObservableProperty]
    private string _chartSummaryText = "Ventas: $0.00 · Costo: $0.00 · Utilidad: $0.00";

    [ObservableProperty]
    private bool _hasChartActivity;

    [ObservableProperty]
    private ISeries[] _profitabilitySeries = [];

    [ObservableProperty]
    private ICartesianAxis[] _xAxes = [];

    [ObservableProperty]
    private ICartesianAxis[] _yAxes = [];

    [ObservableProperty]
    private Paint? _chartTooltipBackgroundPaint;

    [ObservableProperty]
    private Paint? _chartTooltipTextPaint;

    // Actionable panels
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLowStockItems))]
    private int _lowStockTotalCount;

    [ObservableProperty]
    private string _lowStockBadgeText = "0 pendientes";

    [ObservableProperty]
    private bool _hasTopProducts;

    public DashboardViewModel(
        GetDashboardSummaryHandler getSummaryHandler,
        INavigationService navigationService,
        IAppThemeService? themeService = null)
    {
        _getSummaryHandler = getSummaryHandler;
        _navigationService = navigationService;
        _themeService = themeService;
        if (_themeService is not null)
        {
            _isDarkTheme = _themeService.IsEffectiveDarkTheme;
            _themeService.AppearanceChanged += (_, _) =>
            {
                _isDarkTheme = _themeService.IsEffectiveDarkTheme;
                RebuildChart();
            };
        }

        RebuildChart();
    }

    public override string ModuleKey => "dashboard";

    public override string Title => "Tablero";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Dashboard;

    public bool IsTodaySelected => SelectedPeriod == DashboardPeriod.Today;

    public bool IsWeekSelected => SelectedPeriod == DashboardPeriod.Last7Days;

    public bool IsMonthSelected => SelectedPeriod == DashboardPeriod.ThisMonth;

    public bool IsChartMonthSelected => SelectedChartPeriod == DashboardPeriod.ThisMonth;

    public bool IsChartWeekSelected => SelectedChartPeriod == DashboardPeriod.Last7Days;

    public bool IsChartTodaySelected => SelectedChartPeriod == DashboardPeriod.Today;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasSalesTrend => !string.IsNullOrWhiteSpace(SalesTrendText);

    public bool HasMarginWarning => !string.IsNullOrWhiteSpace(MarginCostWarningText);

    public bool HasLowStockItems => LowStockItems.Count > 0;

    public ObservableCollection<DashboardLowStockRowViewModel> LowStockItems { get; } = [];

    public ObservableCollection<DashboardTopProductRowViewModel> TopProducts { get; } = [];

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    public void ApplyThemeColors(bool isDarkTheme)
    {
        _isDarkTheme = isDarkTheme;
        RebuildChart();
    }

    [RelayCommand]
    private Task SelectPeriodAsync(string periodKey)
    {
        var nextPeriod = ParsePeriod(periodKey);
        if (nextPeriod == SelectedPeriod)
        {
            return Task.CompletedTask;
        }

        SelectedPeriod = nextPeriod;
        return LoadAsync();
    }

    [RelayCommand]
    private Task SelectChartPeriodAsync(string periodKey)
    {
        var nextPeriod = ParsePeriod(periodKey);
        if (nextPeriod == SelectedChartPeriod)
        {
            return Task.CompletedTask;
        }

        SelectedChartPeriod = nextPeriod;
        return LoadAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private void NavigateToSalesReport() => _navigationService.NavigateTo<SalesReportViewModel>();

    [RelayCommand]
    private void NavigateToProfitByProduct() => _navigationService.NavigateTo<ProfitByProductReportViewModel>();

    [RelayCommand]
    private void NavigateToBusinessIntelligence() => _navigationService.NavigateTo<BusinessIntelligenceHubViewModel>();

    [RelayCommand]
    private void NavigateToExpenses() => _navigationService.NavigateTo<ExpensesHubViewModel>();

    public async Task LoadAsync()
    {
        var requestId = Interlocked.Increment(ref _loadSequence);
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var summary = await _getSummaryHandler.HandleAsync(SelectedPeriod, SelectedChartPeriod);
            if (requestId != _loadSequence)
            {
                return;
            }

            ApplySummary(summary);
        }
        catch (InvalidOperationException ex)
        {
            if (requestId == _loadSequence)
            {
                ErrorMessage = $"No se pudo cargar el resumen del tablero: {ex.Message}";
            }
        }
        finally
        {
            if (requestId == _loadSequence)
            {
                IsLoading = false;
            }
        }
    }

    private static DashboardPeriod ParsePeriod(string periodKey) => periodKey switch
    {
        "week" => DashboardPeriod.Last7Days,
        "month" => DashboardPeriod.ThisMonth,
        _ => DashboardPeriod.Today,
    };

    private void ApplySummary(DashboardSummaryDto summary)
    {
        _lastSummary = summary;
        PeriodRangeLabel = summary.PeriodRangeLabel;

        var monthName = string.IsNullOrWhiteSpace(summary.CurrentMonthName)
            ? EsMxCulture.DateTimeFormat.GetMonthName(DateTime.Now.Month).ToLower(EsMxCulture)
            : summary.CurrentMonthName;

        // KPI 1: Sales
        SalesCardTitle = summary.Period switch
        {
            DashboardPeriod.Today => "Ventas de hoy",
            DashboardPeriod.Last7Days => "Ventas (7 días)",
            _ => $"Ventas de {monthName}",
        };
        SalesTotalText = FormatCurrency(summary.SalesTotal);
        var ticketWord = summary.SalesTicketsCount == 1 ? "ticket" : "tickets";
        SalesSubtext = $"{summary.SalesTicketsCount} {ticketWord} · Promedio {FormatCurrency(summary.AverageTicket)}";

        if (summary.SalesChangePercent.HasValue)
        {
            var delta = summary.SalesChangePercent.Value;
            var prefix = delta > 0m ? "+" : string.Empty;
            var comparisonLabel = summary.Period switch
            {
                DashboardPeriod.Today => "vs ayer",
                DashboardPeriod.Last7Days => "vs 7d prev.",
                _ => "vs mes prev.",
            };

            SalesTrendText = $"{prefix}{delta.ToString("0.0", EsMxCulture)}% {comparisonLabel}";
            IsSalesTrendPositive = delta >= 0m;
            IsSalesTrendNegative = delta < 0m;
        }
        else
        {
            SalesTrendText = null;
            IsSalesTrendPositive = false;
            IsSalesTrendNegative = false;
        }

        // KPI 2: Gross Margin
        GrossMarginPercentText = summary.GrossMarginPercent.HasValue
            ? $"{summary.GrossMarginPercent.Value.ToString("0.0", EsMxCulture)}%"
            : "—";
        GrossProfitSubtext = $"Utilidad bruta: {FormatCurrency(summary.GrossProfitTotal)}";
        MarginCostWarningText = summary.ItemsWithoutCostCount > 0
            ? $"{summary.ItemsWithoutCostCount} renglón(es) vendidos sin costo registrado"
            : null;

        // KPI 3: Expenses (current month)
        ExpensesCardTitle = $"Gastos de {monthName}";
        ExpensesTotalText = FormatCurrency(summary.ExpensesTotal);
        var expenseWord = summary.ExpensesCount == 1 ? "movimiento" : "movimientos";
        ExpensesSubtext = $"{summary.ExpensesCount} {expenseWord}";

        // KPI 4: Inventory Value
        InventoryValueText = FormatCurrency(summary.InventoryValueAtCost);
        var activeWord = summary.ActiveProductsCount == 1 ? "producto activo" : "productos activos";
        InventorySubtext = summary.LowStockTotalCount == 0
            ? $"{summary.ActiveProductsCount} {activeWord}"
            : $"{summary.ActiveProductsCount} activos · {summary.LowStockTotalCount} en alerta";

        // Chart summary (Rentabilidad bruta: Ventas vs. Costo de lo vendido)
        var chartMarginSuffix = summary.ChartGrossMarginPercent.HasValue
            ? $" ({summary.ChartGrossMarginPercent.Value.ToString("0.0", EsMxCulture)}%)"
            : string.Empty;
        ChartSummaryText =
            $"Ventas: {FormatCurrency(summary.ChartSalesTotal)} · Costo: {FormatCurrency(summary.ChartCostOfGoodsSold)} · Utilidad: {FormatCurrency(summary.ChartGrossProfitTotal)}{chartMarginSuffix}";
        HasChartActivity = summary.ProfitabilitySeries.Any(p => p.SalesTotal > 0m || p.CostOfGoodsSold > 0m);
        RebuildChart();

        // Low stock list
        LowStockItems.Clear();
        foreach (var item in summary.LowStockItems)
        {
            LowStockItems.Add(new DashboardLowStockRowViewModel(
                Name: item.Name,
                SupplierDisplay: string.IsNullOrWhiteSpace(item.SupplierName) ? "Sin proveedor" : item.SupplierName,
                StockDisplay: $"{FormatQuantity(item.CurrentStock)} {item.UnitSymbol}",
                MinStockDisplay: item.MinStock.HasValue ? $"{FormatQuantity(item.MinStock.Value)} {item.UnitSymbol}" : "—",
                RotationDisplay: item.UnitsSoldLast30Days > 0m
                    ? $"{FormatQuantity(item.UnitsSoldLast30Days)} {item.UnitSymbol}"
                    : "0",
                StatusBadgeText: item.IsOutOfStock ? "Agotado" : "Stock bajo",
                IsOutOfStock: item.IsOutOfStock));
        }

        LowStockTotalCount = summary.LowStockTotalCount;
        LowStockBadgeText = summary.LowStockTotalCount == 0
            ? "Al día"
            : summary.LowStockTotalCount == 1
                ? "1 producto"
                : $"{summary.LowStockTotalCount} productos";
        OnPropertyChanged(nameof(HasLowStockItems));

        // Top products list
        TopProducts.Clear();
        foreach (var product in summary.TopProducts)
        {
            TopProducts.Add(new DashboardTopProductRowViewModel(
                Name: product.Name,
                QuantityDisplay: $"{FormatQuantity(product.QuantitySold)} {product.UnitSymbol}",
                RevenueText: FormatCurrency(product.RevenueTotal),
                ProfitText: product.GrossProfit.HasValue ? FormatCurrency(product.GrossProfit.Value) : "—"));
        }

        HasTopProducts = TopProducts.Count > 0;
    }

    private void RebuildChart()
    {
        var points = _lastSummary?.ProfitabilitySeries ?? [];
        var labels = points.Select(p => p.Label).ToArray();
        var tooltipLabels = points.Select(p => p.TooltipLabel).ToArray();
        var salesValues = points.Select(p => p.SalesTotal).ToArray();
        var costValues = points.Select(p => p.CostOfGoodsSold).ToArray();

        var palette = _themeService?.CurrentPalette ?? AppAccentPalette.Default;
        var salesStrokeColor = SKColor.Parse(_isDarkTheme ? palette.DarkForeground : palette.LightForeground);
        var salesFillColor = salesStrokeColor.WithAlpha(_isDarkTheme ? (byte)34 : (byte)30);
        var costStrokeColor = _isDarkTheme ? CostDarkStroke : CostLightStroke;
        var axisLabelColor = _isDarkTheme ? AxisLabelDark : AxisLabelLight;
        var separatorColor = _isDarkTheme ? GridSeparatorDark : GridSeparatorLight;

        ChartTooltipBackgroundPaint = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight);
        ChartTooltipTextPaint = new SolidColorPaint(_isDarkTheme ? TooltipTextDark : TooltipTextLight);

        string FormatXTooltip(int index)
            => index >= 0 && index < tooltipLabels.Length ? tooltipLabels[index] : string.Empty;

        ProfitabilitySeries =
        [
            new LineSeries<decimal>
            {
                Name = "Ventas",
                Values = salesValues,
                Stroke = new SolidColorPaint(salesStrokeColor) { StrokeThickness = 2.5f },
                Fill = new SolidColorPaint(salesFillColor),
                GeometryStroke = new SolidColorPaint(salesStrokeColor) { StrokeThickness = 2f },
                GeometryFill = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight),
                GeometrySize = points.Count <= 16 ? 7 : 4.5,
                LineSmoothness = 0.25,
                XToolTipLabelFormatter = point => FormatXTooltip((int)Math.Round(point.Coordinate.SecondaryValue)),
                YToolTipLabelFormatter = point => FormatCurrency((decimal)point.Coordinate.PrimaryValue),
            },
            new LineSeries<decimal>
            {
                Name = "Costo",
                Values = costValues,
                Stroke = new SolidColorPaint(costStrokeColor) { StrokeThickness = 2f },
                Fill = null,
                GeometryStroke = new SolidColorPaint(costStrokeColor) { StrokeThickness = 2f },
                GeometryFill = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight),
                GeometrySize = points.Count <= 16 ? 6 : 4,
                LineSmoothness = 0.25,
                XToolTipLabelFormatter = point => FormatXTooltip((int)Math.Round(point.Coordinate.SecondaryValue)),
                YToolTipLabelFormatter = point => FormatCurrency((decimal)point.Coordinate.PrimaryValue),
            },
        ];

        XAxes =
        [
            new Axis
            {
                Labels = labels,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = null,
                TextSize = 11.5,
                MinStep = points.Count > 20 ? 2 : 1,
            },
        ];

        YAxes =
        [
            new Axis
            {
                MinLimit = 0,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = new SolidColorPaint(separatorColor) { StrokeThickness = 1f },
                TextSize = 11.5,
                Labeler = value => FormatAxisCurrency((decimal)value),
            },
        ];
    }

    private static string FormatCurrency(decimal amount)
        => amount.ToString("C", EsMxCulture);

    private static string FormatAxisCurrency(decimal amount)
    {
        if (Math.Abs(amount) >= 1000m)
        {
            return $"${(amount / 1000m).ToString("0.#", EsMxCulture)}k";
        }

        return amount.ToString("C0", EsMxCulture);
    }

    private static string FormatQuantity(decimal quantity)
        => quantity.ToString("0.##", EsMxCulture);
}

public sealed record DashboardLowStockRowViewModel(
    string Name,
    string SupplierDisplay,
    string StockDisplay,
    string MinStockDisplay,
    string RotationDisplay,
    string StatusBadgeText,
    bool IsOutOfStock);

public sealed record DashboardTopProductRowViewModel(
    string Name,
    string QuantityDisplay,
    string RevenueText,
    string ProfitText);
