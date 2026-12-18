using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using LiveChartsCore;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Painting;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed partial class SalesPatternsViewModel : PageViewModelBase
{
    private static readonly CultureInfo EsMxCulture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly SKColor HourLightBar = SKColor.Parse("#0F766E");
    private static readonly SKColor HourDarkBar = SKColor.Parse("#2DD4BF");

    private static readonly SKColor AxisLabelLight = SKColor.Parse("#616161");
    private static readonly SKColor AxisLabelDark = SKColor.Parse("#9E9E9E");

    private static readonly SKColor GridSeparatorLight = new(0x00, 0x00, 0x00, 18);
    private static readonly SKColor GridSeparatorDark = new(0xFF, 0xFF, 0xFF, 22);

    private static readonly SKColor TooltipBgLight = SKColor.Parse("#FFFFFF");
    private static readonly SKColor TooltipTextLight = SKColor.Parse("#1F1F1F");
    private static readonly SKColor TooltipBgDark = SKColor.Parse("#2D2D2D");
    private static readonly SKColor TooltipTextDark = SKColor.Parse("#F3F3F3");

    private readonly GetSalesPatternsHandler _handler;
    private readonly IAppThemeService? _themeService;
    private SalesPatternsDto? _lastData;
    private bool _isDarkTheme;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is30DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is90DaysSelected))]
    [NotifyPropertyChangedFor(nameof(IsThisYearSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllTimeSelected))]
    private BiPeriod _selectedPeriod = BiPeriod.Last30Days;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private string _periodLabel = "Últimos 30 días";

    [ObservableProperty]
    private string _busiestDayTitle = "—";

    [ObservableProperty]
    private string _busiestDaySubtitle = "Sin ventas en el periodo";

    [ObservableProperty]
    private string _peakHourTitle = "—";

    [ObservableProperty]
    private string _peakHourSubtitle = "Sin ventas en el periodo";

    [ObservableProperty]
    private string _totalSalesText = "$0.00";

    [ObservableProperty]
    private string _totalTicketsSubtitle = "0 tickets completados";

    [ObservableProperty]
    private string _averageTicketText = "$0.00";

    [ObservableProperty]
    private ISeries[] _weekdaySeries = [];

    [ObservableProperty]
    private ICartesianAxis[] _weekdayXAxes = [];

    [ObservableProperty]
    private ICartesianAxis[] _weekdayYAxes = [];

    [ObservableProperty]
    private ISeries[] _hourSeries = [];

    [ObservableProperty]
    private ICartesianAxis[] _hourXAxes = [];

    [ObservableProperty]
    private ICartesianAxis[] _hourYAxes = [];

    [ObservableProperty]
    private Paint _chartTooltipBackgroundPaint = new SolidColorPaint(TooltipBgLight);

    [ObservableProperty]
    private Paint _chartTooltipTextPaint = new SolidColorPaint(TooltipTextLight);

    public SalesPatternsViewModel(
        GetSalesPatternsHandler handler,
        IAppThemeService? themeService = null)
    {
        _handler = handler;
        _themeService = themeService;
        if (_themeService is not null)
        {
            _isDarkTheme = _themeService.IsEffectiveDarkTheme;
            _themeService.AppearanceChanged += (_, _) =>
            {
                _isDarkTheme = _themeService.IsEffectiveDarkTheme;
                RebuildCharts();
            };
        }
    }

    public override string ModuleKey => "business-intelligence";
    public override string Title => "Patrones de venta";
    public override string Subtitle => string.Empty;
    public override string IconData => AppIcons.Intelligence;

    public bool Is30DaysSelected => SelectedPeriod == BiPeriod.Last30Days;
    public bool Is90DaysSelected => SelectedPeriod == BiPeriod.Last90Days;
    public bool IsThisYearSelected => SelectedPeriod == BiPeriod.ThisYear;
    public bool IsAllTimeSelected => SelectedPeriod == BiPeriod.AllTime;

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    public Task RefreshAsync() => LoadAsync();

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
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        var version = Interlocked.Increment(ref _loadVersion);

        IsLoading = true;
        HasError = false;
        ErrorMessage = string.Empty;

        try
        {
            var dto = await _handler.HandleAsync(SelectedPeriod, cts.Token);
            cts.Token.ThrowIfCancellationRequested();

            _lastData = dto;
            PeriodLabel = dto.PeriodLabel;
            TotalSalesText = FormatCurrency(dto.TotalSales);
            TotalTicketsSubtitle = dto.TotalTickets == 1
                ? "1 ticket completado"
                : $"{dto.TotalTickets:N0} tickets completados";
            AverageTicketText = FormatCurrency(dto.AverageTicket);

            if (dto.BusiestDayLabel is not null)
            {
                BusiestDayTitle = dto.BusiestDayLabel;
                BusiestDaySubtitle = $"{FormatCurrency(dto.BusiestDaySales)} · {FormatTickets(dto.BusiestDayTickets)}";
            }
            else
            {
                BusiestDayTitle = "—";
                BusiestDaySubtitle = "Sin ventas en el periodo";
            }

            if (dto.PeakHourLabel is not null)
            {
                PeakHourTitle = dto.PeakHourLabel;
                PeakHourSubtitle = $"{FormatCurrency(dto.PeakHourSales)} · {FormatTickets(dto.PeakHourTickets)}";
            }
            else
            {
                PeakHourTitle = "—";
                PeakHourSubtitle = "Sin ventas en el periodo";
            }

            IsEmpty = dto.TotalTickets == 0;
            RebuildCharts();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
            {
                HasError = true;
                ErrorMessage = $"No se pudieron cargar los patrones de venta: {ex.Message}";
            }
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private void RebuildCharts()
    {
        var palette = _themeService?.CurrentPalette ?? AppAccentPalette.Default;
        var accentColor = SKColor.Parse(_isDarkTheme ? palette.DarkForeground : palette.LightForeground);
        var hourColor = _isDarkTheme ? HourDarkBar : HourLightBar;
        var axisLabelColor = _isDarkTheme ? AxisLabelDark : AxisLabelLight;
        var separatorColor = _isDarkTheme ? GridSeparatorDark : GridSeparatorLight;

        ChartTooltipBackgroundPaint = new SolidColorPaint(_isDarkTheme ? TooltipBgDark : TooltipBgLight);
        ChartTooltipTextPaint = new SolidColorPaint(_isDarkTheme ? TooltipTextDark : TooltipTextLight);

        if (_lastData is null)
        {
            WeekdaySeries = [];
            HourSeries = [];
            return;
        }

        var weekdays = _lastData.ByWeekday;
        WeekdaySeries =
        [
            new ColumnSeries<decimal>
            {
                Name = "Ventas",
                Values = weekdays.Select(d => d.SalesTotal).ToArray(),
                Fill = new SolidColorPaint(accentColor),
                MaxBarWidth = 42,
                Rx = 4,
                Ry = 4,
                XToolTipLabelFormatter = point =>
                {
                    var idx = (int)Math.Round(point.Coordinate.SecondaryValue);
                    return idx >= 0 && idx < weekdays.Count ? weekdays[idx].Label : string.Empty;
                },
                YToolTipLabelFormatter = point =>
                {
                    var idx = (int)Math.Round(point.Coordinate.SecondaryValue);
                    var amount = FormatCurrency((decimal)point.Coordinate.PrimaryValue);
                    if (idx >= 0 && idx < weekdays.Count)
                    {
                        var item = weekdays[idx];
                        return $"{amount} · {FormatTickets(item.TicketsCount)} (prom. {FormatCurrency(item.AverageTicket)})";
                    }
                    return amount;
                },
            },
        ];

        WeekdayXAxes =
        [
            new Axis
            {
                Labels = weekdays.Select(d => d.ShortLabel).ToArray(),
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = null,
                TextSize = 12,
                MinStep = 1,
            },
        ];

        WeekdayYAxes =
        [
            new Axis
            {
                MinLimit = 0,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = new SolidColorPaint(separatorColor),
                TextSize = 11,
                Labeler = v => FormatCompactCurrency((decimal)v),
            },
        ];

        var hours = _lastData.ByHour;
        HourSeries =
        [
            new ColumnSeries<decimal>
            {
                Name = "Ventas por hora",
                Values = hours.Select(h => h.SalesTotal).ToArray(),
                Fill = new SolidColorPaint(hourColor),
                MaxBarWidth = 28,
                Rx = 3,
                Ry = 3,
                XToolTipLabelFormatter = point =>
                {
                    var idx = (int)Math.Round(point.Coordinate.SecondaryValue);
                    return idx >= 0 && idx < hours.Count ? hours[idx].RangeLabel : string.Empty;
                },
                YToolTipLabelFormatter = point =>
                {
                    var idx = (int)Math.Round(point.Coordinate.SecondaryValue);
                    var amount = FormatCurrency((decimal)point.Coordinate.PrimaryValue);
                    if (idx >= 0 && idx < hours.Count)
                    {
                        var item = hours[idx];
                        return $"{amount} · {FormatTickets(item.TicketsCount)} (prom. {FormatCurrency(item.AverageTicket)})";
                    }
                    return amount;
                },
            },
        ];

        HourXAxes =
        [
            new Axis
            {
                Labels = hours.Select(h => h.Label).ToArray(),
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = null,
                TextSize = 11,
                MinStep = 1,
            },
        ];

        HourYAxes =
        [
            new Axis
            {
                MinLimit = 0,
                LabelsPaint = new SolidColorPaint(axisLabelColor),
                SeparatorsPaint = new SolidColorPaint(separatorColor),
                TextSize = 11,
                Labeler = v => FormatCompactCurrency((decimal)v),
            },
        ];
    }

    private static string FormatCurrency(decimal amount) => amount.ToString("C2", EsMxCulture);

    private static string FormatCompactCurrency(decimal amount)
        => Math.Abs(amount) >= 1000m
            ? $"${(amount / 1000m).ToString("0.#", EsMxCulture)}k"
            : $"${amount.ToString("0", EsMxCulture)}";

    private static string FormatTickets(int count)
        => count == 1 ? "1 ticket" : $"{count:N0} tickets";
}
