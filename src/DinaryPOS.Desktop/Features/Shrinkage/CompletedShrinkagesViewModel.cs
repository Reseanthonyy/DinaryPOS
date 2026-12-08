using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Shrinkage;

public sealed partial class CompletedShrinkageRowViewModel : ObservableObject
{
    private readonly Action<CompletedShrinkageRowViewModel> _onViewDetail;

    public CompletedShrinkageRowViewModel(
        ShrinkageSummaryDto dto,
        Action<CompletedShrinkageRowViewModel> onViewDetail)
    {
        Dto = dto;
        _onViewDetail = onViewDetail;
    }

    public ShrinkageSummaryDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? "1 producto"
        : $"{Dto.ItemsCount} productos";

    public string UnitsDisplay => $"{Dto.TotalUnits.ToString("0.####", CultureInfo.InvariantCulture)} uds.";

    public string CostLossText => $"${Dto.TotalCostLoss:N2}";

    [RelayCommand]
    private void ViewDetail() => _onViewDetail(this);
}

public sealed partial class CompletedShrinkagesViewModel : PageViewModelBase
{
    private readonly GetShrinkagesHandler _getShrinkages;
    private readonly TimeProvider _timeProvider;
    private readonly IToastService _toast;
    private int _loadVersion;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private string _datePreset = "month";

    [ObservableProperty]
    private DateTime? _customFromDate = DateTime.Today;

    [ObservableProperty]
    private DateTime? _customToDate = DateTime.Today;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private string _totalCostLossText = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailModalOpen))]
    private ShrinkageDetailDto? _selectedDetail;

    public CompletedShrinkagesViewModel(
        GetShrinkagesHandler getShrinkages,
        TimeProvider timeProvider,
        IToastService toast)
    {
        _getShrinkages = getShrinkages;
        _timeProvider = timeProvider;
        _toast = toast;
    }

    public override string ModuleKey => "shrinkage-completed";

    public override string Title => "Mermas concluidas";

    public override string Subtitle => "Historial de consulta de mermas aplicadas al inventario.";

    public override string IconData => AppIcons.CheckCircle;

    public ObservableCollection<CompletedShrinkageRowViewModel> Shrinkages { get; } = [];

    public ObservableCollection<ShrinkageDetailItemRowViewModel> DetailItems { get; } = [];

    public bool HasShrinkages => Shrinkages.Count > 0;

    public bool IsEmpty => !IsLoading && Shrinkages.Count == 0;

    public bool IsDetailModalOpen => SelectedDetail is not null;

    public bool IsTodaySelected => DatePreset == "today";
    public bool IsWeekSelected => DatePreset == "week";
    public bool IsMonthSelected => DatePreset == "month";
    public bool IsAllSelected => DatePreset == "all";
    public bool IsCustomSelected => DatePreset == "custom";

    public string DetailDateDisplay => SelectedDetail is null
        ? string.Empty
        : (SelectedDetail.CompletedAtUtc ?? SelectedDetail.UpdatedAtUtc)
            .ToLocalTime()
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string DetailCostLossText => SelectedDetail is null
        ? "$0.00"
        : $"${SelectedDetail.TotalCostLoss:N2}";

    public string DetailSaleLossText => SelectedDetail is null
        ? "$0.00"
        : $"${SelectedDetail.TotalSaleValueLoss:N2}";

    public override void OnNavigatedTo() => _ = LoadAsync();

    partial void OnSearchTextChanged(string value) => _ = LoadAsync();

    partial void OnCustomFromDateChanged(DateTime? value)
    {
        if (DatePreset == "custom")
        {
            _ = LoadAsync();
        }
    }

    partial void OnCustomToDateChanged(DateTime? value)
    {
        if (DatePreset == "custom")
        {
            _ = LoadAsync();
        }
    }

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        DatePreset = preset;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void CloseDetail()
    {
        SelectedDetail = null;
        DetailItems.Clear();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            var (fromUtc, toUtc) = ResolveDateRange();
            var rows = await _getShrinkages.GetCompletedAsync(fromUtc, toUtc, SearchText);
            if (version != _loadVersion)
            {
                return;
            }

            Shrinkages.Clear();
            foreach (var dto in rows)
            {
                Shrinkages.Add(new CompletedShrinkageRowViewModel(
                    dto,
                    row => _ = OpenDetailAsync(row.Id)));
            }

            CompletedCount = rows.Count;
            var totalLoss = Math.Round(rows.Sum(r => r.TotalCostLoss), 2, MidpointRounding.AwayFromZero);
            TotalCostLossText = $"${totalLoss:N2}";
            OnPropertyChanged(nameof(HasShrinkages));
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    private async Task OpenDetailAsync(Guid shrinkageId)
    {
        var detail = await _getShrinkages.GetDetailAsync(shrinkageId);
        if (detail is null)
        {
            _toast.ShowError("No se encontró el detalle de la merma.");
            return;
        }

        DetailItems.Clear();
        foreach (var item in detail.Items)
        {
            DetailItems.Add(new ShrinkageDetailItemRowViewModel(item));
        }

        SelectedDetail = detail;
        OnPropertyChanged(nameof(DetailDateDisplay));
        OnPropertyChanged(nameof(DetailCostLossText));
        OnPropertyChanged(nameof(DetailSaleLossText));
    }

    private (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolveDateRange()
    {
        var localNow = _timeProvider.GetLocalNow();
        var todayStartLocal = new DateTimeOffset(localNow.Year, localNow.Month, localNow.Day, 0, 0, 0, localNow.Offset);

        return DatePreset switch
        {
            "today" => (todayStartLocal.ToUniversalTime(), null),
            "week" => (todayStartLocal.AddDays(-6).ToUniversalTime(), null),
            "month" => (new DateTimeOffset(localNow.Year, localNow.Month, 1, 0, 0, 0, localNow.Offset).ToUniversalTime(), null),
            "custom" => ResolveCustomRange(localNow.Offset),
            _ => (null, null),
        };
    }

    private (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolveCustomRange(TimeSpan offset)
    {
        DateTimeOffset? fromUtc = CustomFromDate.HasValue
            ? new DateTimeOffset(CustomFromDate.Value.Year, CustomFromDate.Value.Month, CustomFromDate.Value.Day, 0, 0, 0, offset).ToUniversalTime()
            : null;

        DateTimeOffset? toUtc = CustomToDate.HasValue
            ? new DateTimeOffset(CustomToDate.Value.Year, CustomToDate.Value.Month, CustomToDate.Value.Day, 23, 59, 59, 999, offset).ToUniversalTime()
            : null;

        return (fromUtc, toUtc);
    }
}
