using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

internal static class InventoryCountFormatting
{
    public static string FormatQuantity(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string FormatSignedUnits(decimal value)
    {
        if (value > 0m)
        {
            return $"+{FormatQuantity(value)}";
        }

        if (value < 0m)
        {
            return $"-{FormatQuantity(Math.Abs(value))}";
        }

        return "0";
    }

    public static string FormatSignedCurrency(decimal value)
    {
        if (value > 0m)
        {
            return $"+${value.ToString("N2", CultureInfo.InvariantCulture)}";
        }

        if (value < 0m)
        {
            return $"-${Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture)}";
        }

        return "$0.00";
    }
}

public sealed partial class CompletedInventoryCountsViewModel : PageViewModelBase
{
    private readonly GetInventoryCountsHandler _getInventoryCounts;
    private int _loadVersion;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private InventoryCountDetailModalViewModel? _selectedDetail;

    public CompletedInventoryCountsViewModel(GetInventoryCountsHandler getInventoryCounts)
    {
        _getInventoryCounts = getInventoryCounts;
    }

    public override string ModuleKey => "inventory-counts-completed";

    public override string Title => "Inventarios concluidos";

    public override string Subtitle => "Historial de conteos físicos aplicados al inventario.";

    public override string IconData => AppIcons.CheckCircle;

    public override string StatusLabel => "Activo";

    public ObservableCollection<CompletedInventoryCountRowViewModel> Counts { get; } = [];

    public bool HasCounts => Counts.Count > 0;

    public bool IsEmpty => !IsLoading && Counts.Count == 0;

    public bool IsDetailOpen => SelectedDetail is not null;

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value) => _ = DebouncedLoadAsync();

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var items = await _getInventoryCounts.GetCompletedAsync(SearchText);
            if (version != _loadVersion)
            {
                return;
            }

            Counts.Clear();
            foreach (var item in items)
            {
                Counts.Add(new CompletedInventoryCountRowViewModel(item, OpenDetailAsync));
            }

            OnPropertyChanged(nameof(HasCounts));
            OnPropertyChanged(nameof(IsEmpty));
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
        var version = ++_loadVersion;
        await Task.Delay(200);
        if (version != _loadVersion)
        {
            return;
        }

        await LoadAsync();
    }

    private async Task OpenDetailAsync(Guid inventoryCountId)
    {
        var detail = await _getInventoryCounts.GetDetailAsync(inventoryCountId);
        if (detail is not null)
        {
            SelectedDetail = new InventoryCountDetailModalViewModel(detail);
        }
    }

    [RelayCommand]
    private void CloseDetail() => SelectedDetail = null;
}

public sealed class CompletedInventoryCountRowViewModel
{
    public CompletedInventoryCountRowViewModel(
        InventoryCountSummaryDto dto,
        Func<Guid, Task> onViewDetail)
    {
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
    }

    public InventoryCountSummaryDto Dto { get; }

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
        ? "1 prod."
        : $"{Dto.ItemsCount} prod.";

    public string NetUnitDifferenceText => $"{InventoryCountFormatting.FormatSignedUnits(Dto.NetUnitDifference)} u.";

    public string CostDifferenceText => InventoryCountFormatting.FormatSignedCurrency(Dto.TotalCostDifference);

    public bool IsPositiveNet => Dto.NetUnitDifference > 0m;

    public bool IsNegativeNet => Dto.NetUnitDifference < 0m;

    public bool IsZeroNet => Dto.NetUnitDifference == 0m;

    public bool IsPositiveCost => Dto.TotalCostDifference > 0m;

    public bool IsNegativeCost => Dto.TotalCostDifference < 0m;

    public bool IsZeroCost => Dto.TotalCostDifference == 0m;

    public IAsyncRelayCommand ViewDetailCommand { get; }
}

public sealed class InventoryCountDetailModalViewModel
{
    public InventoryCountDetailModalViewModel(InventoryCountDetailDto dto)
    {
        Dto = dto;
        Items = dto.Items.Select(i => new InventoryCountDetailLineViewModel(i)).ToList();
    }

    public InventoryCountDetailDto Dto { get; }

    public bool IsDraft => Dto.Status == InventoryCountStatus.Draft;

    public string Title => IsDraft ? $"Borrador {Dto.FolioDisplay}" : $"Inventario {Dto.FolioDisplay}";

    public string LivePreviewSubtitle => IsDraft
        ? "Existencias y precio costo actuales del catálogo"
        : "Snapshot histórico congelado al concluir (no modificable)";

    public bool HasItemsWithoutCost => Dto.Items.Any(i => !i.UnitCostSnapshot.HasValue);

    public string DateTimeDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string? Notes => Dto.Notes;

    public string CountedProductsSummary => Dto.Items.Count == 1
        ? "1 producto"
        : $"{Dto.Items.Count} productos";

    public string OverageText => $"+{InventoryCountFormatting.FormatQuantity(Dto.TotalOverageUnits)} u.";

    public string ShortageText => Dto.TotalShortageUnits > 0m
        ? $"-{InventoryCountFormatting.FormatQuantity(Dto.TotalShortageUnits)} u."
        : "0 u.";

    public string NetUnitDifferenceText => $"{InventoryCountFormatting.FormatSignedUnits(Dto.NetUnitDifference)} u.";

    public string CostDifferenceText => InventoryCountFormatting.FormatSignedCurrency(Dto.TotalCostDifference);

    public bool IsPositiveCost => Dto.TotalCostDifference > 0m;

    public bool IsNegativeCost => Dto.TotalCostDifference < 0m;

    public bool IsZeroCost => Dto.TotalCostDifference == 0m;

    public IReadOnlyList<InventoryCountDetailLineViewModel> Items { get; }
}

public sealed class InventoryCountDetailLineViewModel
{
    public InventoryCountDetailLineViewModel(InventoryCountDetailItemDto dto)
    {
        ProductName = dto.ProductName;
        BarcodeDisplay = string.IsNullOrWhiteSpace(dto.BarcodeSnapshot) ? "Sin código" : dto.BarcodeSnapshot;
        SupplierDisplay = string.IsNullOrWhiteSpace(dto.SupplierNameSnapshot) ? "Sin proveedor" : dto.SupplierNameSnapshot;
        MetaSubtitle = $"{BarcodeDisplay} · {SupplierDisplay}";
        PreviousStockText = $"{InventoryCountFormatting.FormatQuantity(dto.PreviousStockSnapshot)} {dto.UnitSymbol}";
        CountedText = $"{InventoryCountFormatting.FormatQuantity(dto.CountedQuantity)} {dto.UnitSymbol}";
        Difference = dto.Difference;
        DifferenceText = InventoryCountFormatting.FormatSignedUnits(dto.Difference);
        UnitCostText = dto.UnitCostSnapshot.HasValue
            ? $"${dto.UnitCostSnapshot.Value.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        CostDifference = dto.CostDifference;
        HasUnitCost = dto.UnitCostSnapshot.HasValue;
        CostDifferenceText = dto.UnitCostSnapshot.HasValue
            ? InventoryCountFormatting.FormatSignedCurrency(dto.CostDifference)
            : "—";
        IsInactiveProduct = !dto.IsProductActive;
    }

    public string ProductName { get; }

    public string BarcodeDisplay { get; }

    public string SupplierDisplay { get; }

    public string MetaSubtitle { get; }

    public string PreviousStockText { get; }

    public string CountedText { get; }

    public decimal Difference { get; }

    public string DifferenceText { get; }

    public string UnitCostText { get; }

    public decimal CostDifference { get; }

    public bool HasUnitCost { get; }

    public string CostDifferenceText { get; }

    public bool IsInactiveProduct { get; }

    public bool IsPositive => Difference > 0m;

    public bool IsNegative => Difference < 0m;

    public bool IsZero => Difference == 0m;

    public bool IsPositiveCost => HasUnitCost && CostDifference > 0m;

    public bool IsNegativeCost => HasUnitCost && CostDifference < 0m;

    public bool IsZeroCost => !IsPositiveCost && !IsNegativeCost;
}
