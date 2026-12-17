using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;
using LiveChartsCore;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using LiveChartsCore.Painting;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed partial class ShrinkageReportViewModel : PageViewModelBase
{
    private static readonly CultureInfo EsMxCulture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly SKColor QuantityLightStroke = SKColor.Parse("#D97706");
    private static readonly SKColor QuantityDarkStroke = SKColor.Parse("#F59E0B");

    private static readonly SKColor AxisLabelLight = SKColor.Parse("#616161");
    private static readonly SKColor AxisLabelDark = SKColor.Parse("#9E9E9E");

    private static readonly SKColor GridSeparatorLight = new(0x00, 0x00, 0x00, 18);
    private static readonly SKColor GridSeparatorDark = new(0xFF, 0xFF, 0xFF, 22);

    private static readonly SKColor TooltipBgLight = SKColor.Parse("#FFFFFF");
    private static readonly SKColor TooltipTextLight = SKColor.Parse("#1F1F1F");
    private static readonly SKColor TooltipBgDark = SKColor.Parse("#2D2D2D");
    private static readonly SKColor TooltipTextDark = SKColor.Parse("#F3F3F3");

    private readonly GetShrinkageReportHandler _handler;
    private readonly IAppThemeService? _themeService;
    private readonly TimeProvider _timeProvider;

    private IReadOnlyList<ShrinkageReportProductDto> _lastChartItems = [];
    private bool _isDarkTheme;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChartTab))]
    [NotifyPropertyChangedFor(nameof(IsTableTab))]
    private string _activeTab = "chart";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsYearSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private string _datePreset = "month";

    [ObservableProperty]
    private DateTime? _customFromDate = DateTime.Today;

    [ObservableProperty]
    private DateTime? _customToDate = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTop10Selected))]
    [NotifyPropertyChangedFor(nameof(IsTop15Selected))]
    [NotifyPropertyChangedFor(nameof(IsTop25Selected))]
    private int _topChartCount = 15;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProductHeader))]
    [NotifyPropertyChangedFor(nameof(QuantityHeader))]
    [NotifyPropertyChangedFor(nameof(CostHeader))]
    private ShrinkageReportSortBy _sortBy = ShrinkageReportSortBy.Cost;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProductHeader))]
    [NotifyPropertyChangedFor(nameof(QuantityHeader))]
    [NotifyPropertyChangedFor(nameof(CostHeader))]
    private bool _isSortDescending = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _productsCount;

    [ObservableProperty]
    private string _totalUnitsText = "0";

    [ObservableProperty]
    private string _totalCostText = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItemsWithoutCost))]
    private string? _itemsWithoutCostNote;

    // Chart
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChartEmpty))]
    private bool _hasChartData;

    [ObservableProperty]
    private ISeries[] _shrinkageSeries = [];

    [ObservableProperty]
    private ICartesianAxis[] _xAxes = [];

    [ObservableProperty]
    private ICartesianAxis[] _yAxes = [];

    [ObservableProperty]
    private Paint? _chartTooltipBackgroundPaint;

    [ObservableProperty]
    private Paint? _chartTooltipTextPaint;

    public ShrinkageReportViewModel(
        GetShrinkageReportHandler handler,
        IAppThemeService? themeService = null,
        TimeProvider? timeProvider = null)
    {
        _handler = handler;
        _themeService = themeService;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);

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

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "reports-shrinkages";

    public override string Title => "Mermas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Shrinkage;

    public override string StatusLabel => "Activo";

    public ObservableCollection<ShrinkageReportRowViewModel> Rows { get; } = [];

    public bool IsChartTab => ActiveTab == "chart";

    public bool IsTableTab => ActiveTab == "table";

    public bool IsChartEmpty => !IsLoading && !HasChartData;

    public bool HasRows => Rows.Count > 0;

    public bool IsTableEmpty => !IsLoading && Rows.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsYearSelected => DatePreset == "year";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public bool IsTop10Selected => TopChartCount == 10;

    public bool IsTop15Selected => TopChartCount == 15;

    public bool IsTop25Selected => TopChartCount == 25;

    public string ProductHeader => FormatHeader("Nombre del producto", ShrinkageReportSortBy.ProductName);

    public string QuantityHeader => FormatHeader("Cantidad", ShrinkageReportSortBy.Quantity);

    public string CostHeader => FormatHeader("Costo", ShrinkageReportSortBy.Cost);

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    public void ApplyThemeColors(bool isDarkTheme)
    {
        _isDarkTheme = isDarkTheme;
        RebuildChart();
    }

    partial void OnDatePresetChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = LoadAsync();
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

    partial void OnSearchTextChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = DebouncedLoadAsync();
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsChartEmpty));
        OnPropertyChanged(nameof(IsTableEmpty));
    }

    [RelayCommand]
    private void SelectTab(string tab) => ActiveTab = tab;

    [RelayCommand]
    private void SetDatePreset(string preset) => DatePreset = preset;

    [RelayCommand]
    private Task SetTopChartCountAsync(string countText)
    {
        if (int.TryParse(countText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            && count is 10 or 15 or 25
            && TopChartCount != count)
        {
            TopChartCount = count;
            return LoadAsync();
        }

        return Task.CompletedTask;
    }

    [RelayCommand]
    private void SortByColumn(string columnKey)
    {
        var nextSort = columnKey switch
        {
            "product" => ShrinkageReportSortBy.ProductName,
            "quantity" => ShrinkageReportSortBy.Quantity,
            _ => ShrinkageReportSortBy.Cost,
        };

        if (SortBy == nextSort)
        {
            IsSortDescending = !IsSortDescending;
        }
        else
        {
            SortBy = nextSort;
            IsSortDescending = nextSort != ShrinkageReportSortBy.ProductName;
        }

        Pagination.ResetToFirstPage();
        _ = LoadAsync();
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
            var (fromUtc, toUtc) = ReportDateRangeHelper.Resolve(
                _timeProvider.GetLocalNow(),
                DatePreset,
                CustomFromDate,
                CustomToDate);

            var result = await _handler.HandleAsync(
                new ShrinkageReportFilter(
                    FromUtc: fromUtc,
                    ToUtc: toUtc,
                    SearchText: SearchText,
                    TopChartCount: TopChartCount,
                    SortBy: SortBy,
                    SortDescending: IsSortDescending),
                Pagination.ToPageRequest(),
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            ProductsCount = result.Summary.ProductsCount;
            TotalUnitsText = result.Summary.TotalUnits.ToString("0.####", CultureInfo.InvariantCulture);
            TotalCostText = FormatCurrency(result.Summary.TotalCost);
            ItemsWithoutCostNote = result.Summary.ItemsWithoutCostCount switch
            {
                0 => null,
                1 => "(1 partida sin costo)",
                _ => $"({result.Summary.ItemsWithoutCostCount} partidas sin costo)",
            };

            _lastChartItems = result.ChartItems;
            HasChartData = _lastChartItems.Count > 0;
            RebuildChart();

            var page = result.TablePage;
            var offset = page.PageSize is > 0 ? (page.PageNumber - 1) * page.PageSize.Value : 0;

            Rows.Clear();
            for (var i = 0; i < page.Items.Count; i++)
            {
                Rows.Add(new ShrinkageReportRowViewModel(offset + i + 1, page.Items[i]));
            }

            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(IsTableEmpty));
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

    private void RebuildChart()
    {
        var items = _lastChartItems;
        var axisLabels = items.Select(p => TruncateLabel(p.ProductName, 18)).ToArray();
        var fullNames = items.Select(p => p.ProductName).ToArray();
        var unitSymbols = items.Select(p => p.UnitSymbol).ToArray();
        var costValues = items.Select(p => p.TotalCost).ToArray();
        var quantityValues = items.Select(p => p.TotalQuantity).ToArray();

        var palette = _themeService?.CurrentPalette ?? AppAccentPalette.Default;
        var costStrokeColor = SKColor.Parse(_isDarkTheme ? palette.DarkForeground : palette.LightForeground);
        var costFillColor = costStrokeColor.WithAlpha(_isDarkTheme ? (byte)32 : (byte)26);
        var quantityStrokeColor = _isDarkTheme ? QuantityDarkStroke : QuantityLightStroke;
        var axisLabelColor = _isDarkTheme ? AxisLabelDark : AxisLabelLight;
        var separatorColor = _isDarkTheme ? GridSeparatorDark : GridSeparatorLight;

        ChartTooltipBackgroundPaint = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight);
        ChartTooltipTextPaint = new SolidColorPaint(_isDarkTheme ? TooltipTextDark : TooltipTextLight);

        string FormatXTooltip(int index)
            => index >= 0 && index < fullNames.Length ? fullNames[index] : string.Empty;

        string FormatQuantityTooltip(int index, decimal value)
        {
            var unit = index >= 0 && index < unitSymbols.Length ? unitSymbols[index] : "pz";
            return $"{value.ToString("0.####", EsMxCulture)} {unit}";
        }

        ShrinkageSeries =
        [
            new LineSeries<decimal>
            {
                Name = "Costo ($)",
                Values = costValues,
                ScalesYAt = 0,
                Stroke = new SolidColorPaint(costStrokeColor) { StrokeThickness = 2.5f },
                Fill = new SolidColorPaint(costFillColor),
                GeometryStroke = new SolidColorPaint(costStrokeColor) { StrokeThickness = 2f },
                GeometryFill = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight),
                GeometrySize = items.Count <= 15 ? 7 : 5,
                LineSmoothness = 0.25,
                XToolTipLabelFormatter = point => FormatXTooltip((int)Math.Round(point.Coordinate.SecondaryValue)),
                YToolTipLabelFormatter = point => FormatCurrency((decimal)point.Coordinate.PrimaryValue),
            },
            new LineSeries<decimal>
            {
                Name = "Cantidad",
                Values = quantityValues,
                ScalesYAt = 1,
                Stroke = new SolidColorPaint(quantityStrokeColor) { StrokeThickness = 2.25f },
                Fill = null,
                GeometryStroke = new SolidColorPaint(quantityStrokeColor) { StrokeThickness = 2f },
                GeometryFill = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight),
                GeometrySize = items.Count <= 15 ? 6.5 : 4.5,
                LineSmoothness = 0.25,
                XToolTipLabelFormatter = point => FormatXTooltip((int)Math.Round(point.Coordinate.SecondaryValue)),
                YToolTipLabelFormatter = point => FormatQuantityTooltip(
                    (int)Math.Round(point.Coordinate.SecondaryValue),
                    (decimal)point.Coordinate.PrimaryValue),
            },
        ];

        XAxes =
        [
            new Axis
            {
                Labels = axisLabels,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = null,
                TextSize = 11,
                LabelsRotation = items.Count > 8 ? -20 : 0,
                MinStep = 1,
            },
        ];

        YAxes =
        [
            new Axis
            {
                Name = "Costo ($)",
                NamePaint = new SolidColorPaint(axisLabelColor),
                NameTextSize = 11.5,
                Position = AxisPosition.Start,
                MinLimit = 0,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = new SolidColorPaint(separatorColor) { StrokeThickness = 1f },
                TextSize = 11.5,
                Labeler = value => FormatAxisCurrency((decimal)value),
            },
            new Axis
            {
                Name = "Cantidad",
                NamePaint = new SolidColorPaint(axisLabelColor),
                NameTextSize = 11.5,
                Position = AxisPosition.End,
                MinLimit = 0,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = null,
                TextSize = 11.5,
                Labeler = value => ((decimal)value).ToString("0.##", EsMxCulture),
            },
        ];
    }

    private string FormatHeader(string baseText, ShrinkageReportSortBy column)
    {
        if (SortBy != column)
        {
            return baseText;
        }

        return IsSortDescending ? $"{baseText} ↓" : $"{baseText} ↑";
    }

    private static string TruncateLabel(string value, int maxLength)
        => value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength - 1), "…");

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
}

public sealed class ShrinkageReportRowViewModel
{
    public ShrinkageReportRowViewModel(int rowNumber, ShrinkageReportProductDto dto)
    {
        RowNumber = rowNumber;
        Dto = dto;
        ProductName = dto.ProductName;
        BarcodeDisplay = string.IsNullOrWhiteSpace(dto.Barcode) ? "Sin código" : dto.Barcode;
        IsInactive = !dto.IsProductActive;
        QuantityText = $"{dto.TotalQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        CostText = $"${dto.TotalCost.ToString("N2", CultureInfo.InvariantCulture)}";
        HasMissingCost = dto.HasMissingCost;
    }

    public int RowNumber { get; }

    public ShrinkageReportProductDto Dto { get; }

    public string ProductName { get; }

    public string BarcodeDisplay { get; }

    public bool IsInactive { get; }

    public string QuantityText { get; }

    public string CostText { get; }

    public bool HasMissingCost { get; }
}
