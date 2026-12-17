using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Domain.Shrinkages;

namespace DinaryPOS.Desktop.Features.Shrinkages;

internal static class ShrinkageFormatting
{
    public static string FormatQuantity(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string FormatCurrency(decimal value)
        => $"${value.ToString("N2", CultureInfo.InvariantCulture)}";
}

public sealed partial class CompletedShrinkagesViewModel : PageViewModelBase
{
    private readonly GetShrinkagesHandler _getShrinkages;
    private readonly GetShrinkageDetailHandler _getShrinkageDetail;
    private readonly TimeProvider _timeProvider;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    private string _searchText = string.Empty;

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
    private bool _isLoading;

    [ObservableProperty]
    private int _shrinkagesCount;

    [ObservableProperty]
    private string _totalUnitsText = "0";

    [ObservableProperty]
    private string _totalCostText = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItemsWithoutCost))]
    private string? _itemsWithoutCostNote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private ShrinkageDetailModalViewModel? _selectedDetail;

    public CompletedShrinkagesViewModel(
        GetShrinkagesHandler getShrinkages,
        GetShrinkageDetailHandler getShrinkageDetail,
        TimeProvider? timeProvider = null)
    {
        _getShrinkages = getShrinkages;
        _getShrinkageDetail = getShrinkageDetail;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "shrinkages-completed";

    public override string Title => "Mermas concluidas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.CheckCircle;

    public override string StatusLabel => "Activo";

    public ObservableCollection<CompletedShrinkageRowViewModel> Shrinkages { get; } = [];

    public bool HasShrinkages => Shrinkages.Count > 0;

    public bool IsEmpty => !IsLoading && Shrinkages.Count == 0;

    public bool IsDetailOpen => SelectedDetail is not null;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsYearSelected => DatePreset == "year";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = DebouncedLoadAsync();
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

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    [RelayCommand]
    private void SetDatePreset(string preset) => DatePreset = preset;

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

            var result = await _getShrinkages.GetCompletedPageAsync(
                fromUtc,
                toUtc,
                SearchText,
                Pagination.ToPageRequest(),
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            var page = result.Page;
            var offset = page.PageSize is > 0 ? (page.PageNumber - 1) * page.PageSize.Value : 0;

            Shrinkages.Clear();
            for (var i = 0; i < page.Items.Count; i++)
            {
                Shrinkages.Add(new CompletedShrinkageRowViewModel(
                    rowNumber: offset + i + 1,
                    dto: page.Items[i],
                    onViewDetail: OpenDetailAsync));
            }

            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
            ShrinkagesCount = page.TotalCount;
            TotalUnitsText = ShrinkageFormatting.FormatQuantity(result.TotalUnits);
            TotalCostText = ShrinkageFormatting.FormatCurrency(result.TotalCost);
            ItemsWithoutCostNote = result.ItemsWithoutCostCount switch
            {
                0 => null,
                1 => "(1 partida sin costo)",
                _ => $"({result.ItemsWithoutCostCount} partidas sin costo)",
            };

            OnPropertyChanged(nameof(HasShrinkages));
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

    private async Task OpenDetailAsync(Guid shrinkageId)
    {
        var detail = await _getShrinkageDetail.HandleAsync(shrinkageId);
        if (detail is not null)
        {
            SelectedDetail = new ShrinkageDetailModalViewModel(detail);
        }
    }

    [RelayCommand]
    private void CloseDetail() => SelectedDetail = null;
}

public sealed class CompletedShrinkageRowViewModel
{
    public CompletedShrinkageRowViewModel(
        int rowNumber,
        ShrinkageSummaryDto dto,
        Func<Guid, Task> onViewDetail)
    {
        RowNumber = rowNumber;
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
    }

    public int RowNumber { get; }

    public ShrinkageSummaryDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string NotesDisplay => string.IsNullOrWhiteSpace(Dto.Notes)
        ? "Sin nota"
        : Dto.Notes;

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? $"1 prod. ({ShrinkageFormatting.FormatQuantity(Dto.TotalUnits)} u.)"
        : $"{Dto.ItemsCount} prod. ({ShrinkageFormatting.FormatQuantity(Dto.TotalUnits)} u.)";

    public string TotalCostText => ShrinkageFormatting.FormatCurrency(Dto.TotalCost);

    public bool HasMissingCost => Dto.ItemsWithoutCostCount > 0;

    public string MissingCostBadge => Dto.ItemsWithoutCostCount == 1
        ? "1 sin costo"
        : $"{Dto.ItemsWithoutCostCount} sin costo";

    public IAsyncRelayCommand ViewDetailCommand { get; }
}

public sealed class ShrinkageDetailModalViewModel
{
    public ShrinkageDetailModalViewModel(ShrinkageDetailDto dto)
    {
        Dto = dto;
        Items = dto.Items.Select(i => new ShrinkageDetailLineViewModel(i)).ToList();
    }

    public ShrinkageDetailDto Dto { get; }

    public bool IsDraft => Dto.Status == ShrinkageStatus.Draft;

    public string Title => IsDraft ? $"Borrador {Dto.FolioDisplay}" : $"Merma {Dto.FolioDisplay}";

    public string LivePreviewSubtitle => IsDraft
        ? "Valores actuales"
        : "Valores históricos";

    public bool HasItemsWithoutCost => Dto.ItemsWithoutCostCount > 0;

    public string ItemsWithoutCostNote => Dto.ItemsWithoutCostCount == 1
        ? "1 partida sin costo registrado ($0.00)."
        : $"{Dto.ItemsWithoutCostCount} partidas sin costo registrado ($0.00).";

    public string DateTimeDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string? Notes => Dto.Notes;

    public string ProductsSummary => Dto.Items.Count == 1
        ? "1 producto"
        : $"{Dto.Items.Count} productos";

    public string TotalUnitsText => $"{ShrinkageFormatting.FormatQuantity(Dto.TotalUnits)} u.";

    public string TotalCostText => ShrinkageFormatting.FormatCurrency(Dto.TotalCost);

    public IReadOnlyList<ShrinkageDetailLineViewModel> Items { get; }
}

public sealed class ShrinkageDetailLineViewModel
{
    public ShrinkageDetailLineViewModel(ShrinkageDetailItemDto dto)
    {
        QuantityText = $"{ShrinkageFormatting.FormatQuantity(dto.Quantity)} {dto.UnitSymbol}";
        ProductName = dto.ProductName;
        BarcodeDisplay = string.IsNullOrWhiteSpace(dto.BarcodeSnapshot) ? "Sin código" : dto.BarcodeSnapshot;
        SupplierDisplay = string.IsNullOrWhiteSpace(dto.SupplierNameSnapshot) ? "Sin proveedor" : dto.SupplierNameSnapshot;
        MetaSubtitle = $"{BarcodeDisplay} · {SupplierDisplay}";
        SalePriceText = ShrinkageFormatting.FormatCurrency(dto.UnitSalePriceSnapshot);
        HasUnitCost = dto.UnitCostSnapshot.HasValue;
        UnitCostText = dto.UnitCostSnapshot.HasValue
            ? ShrinkageFormatting.FormatCurrency(dto.UnitCostSnapshot.Value)
            : "Sin costo";
        LineTotalCostText = ShrinkageFormatting.FormatCurrency(dto.LineTotalCost);
        IsInactiveProduct = !dto.IsProductActive;
    }

    public string QuantityText { get; }

    public string ProductName { get; }

    public string BarcodeDisplay { get; }

    public string SupplierDisplay { get; }

    public string MetaSubtitle { get; }

    public string SalePriceText { get; }

    public bool HasUnitCost { get; }

    public string UnitCostText { get; }

    public string LineTotalCostText { get; }

    public bool IsInactiveProduct { get; }
}
