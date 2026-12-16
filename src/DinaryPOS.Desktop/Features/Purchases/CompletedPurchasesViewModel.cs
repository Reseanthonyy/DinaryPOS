using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Desktop.Features.Purchases;

public sealed partial class CompletedPurchasesViewModel : PageViewModelBase
{
    private readonly GetPurchasesHandler _getPurchases;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    public CompletedPurchasesViewModel(
        GetPurchasesHandler getPurchases,
        GetPurchaseDetailHandler getPurchaseDetail)
    {
        _getPurchases = getPurchases;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
        DetailModal = new PurchaseDetailDialogViewModel(getPurchaseDetail);
        DetailModal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PurchaseDetailDialogViewModel.SelectedDetail)
                or nameof(PurchaseDetailDialogViewModel.IsDetailOpen))
            {
                OnPropertyChanged(e.PropertyName);
            }
        };
    }

    public PaginationStateViewModel Pagination { get; }

    public PurchaseDetailDialogViewModel DetailModal { get; }

    public PurchaseDetailModalViewModel? SelectedDetail => DetailModal.SelectedDetail;

    public bool IsDetailOpen => DetailModal.IsDetailOpen;

    public override string ModuleKey => "purchases-completed";

    public override string Title => "Compras realizadas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.CheckCircle;

    public override string StatusLabel => "Activo";

    public ObservableCollection<CompletedPurchaseRowViewModel> Purchases { get; } = [];

    public bool HasPurchases => Purchases.Count > 0;

    public bool IsEmpty => !IsLoading && Purchases.Count == 0;

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = DebouncedLoadAsync();
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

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
            var page = await _getPurchases.GetCompletedPageAsync(
                Pagination.ToPageRequest(),
                SearchText,
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            Purchases.Clear();
            foreach (var item in page.Items)
            {
                Purchases.Add(new CompletedPurchaseRowViewModel(item, OpenDetailAsync));
            }

            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
            OnPropertyChanged(nameof(HasPurchases));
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

    private Task OpenDetailAsync(Guid purchaseId)
        => DetailModal.OpenAsync(purchaseId);

    [RelayCommand]
    private void CloseDetail() => DetailModal.CloseDetail();
}

public sealed class CompletedPurchaseRowViewModel
{
    public CompletedPurchaseRowViewModel(PurchaseSummaryDto dto, Func<Guid, Task> onViewDetail)
    {
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
    }

    public PurchaseSummaryDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string SupplierDisplay => string.IsNullOrWhiteSpace(Dto.SupplierName)
        ? "Sin proveedor"
        : Dto.SupplierName;

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? $"1 prod. ({Dto.TotalUnitsReceived.ToString("0.####", CultureInfo.InvariantCulture)} u.)"
        : $"{Dto.ItemsCount} prod. ({Dto.TotalUnitsReceived.ToString("0.####", CultureInfo.InvariantCulture)} u.)";

    public string TotalText => $"${Dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public IRelayCommand ViewDetailCommand { get; }
}

public sealed class PurchaseDetailModalViewModel
{
    public PurchaseDetailModalViewModel(PurchaseDetailDto dto)
    {
        Dto = dto;
        Items = dto.Items.Select(i => new PurchaseDetailLineViewModel(i)).ToList();
    }

    public PurchaseDetailDto Dto { get; }

    public bool IsDraft => Dto.Status == PurchaseStatus.Draft;

    public string Title => IsDraft ? $"Borrador {Dto.FolioDisplay}" : $"Compra {Dto.FolioDisplay}";

    public string TotalLabel => IsDraft ? "Total estimado:" : "Total de compra:";

    public string DateTimeDisplay => (Dto.CompletedAtUtc ?? Dto.UpdatedAtUtc)
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public string SupplierDisplay => string.IsNullOrWhiteSpace(Dto.SupplierName)
        ? "Sin proveedor"
        : Dto.SupplierName;

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string? Notes => Dto.Notes;

    public bool AveragePurchasePrice => Dto.AveragePurchasePrice;

    public string AverageBadgeText => Dto.AveragePurchasePrice
        ? "Precio de compra promediado"
        : "Costo directo aplicado";

    public string TotalText => $"${Dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public IReadOnlyList<PurchaseDetailLineViewModel> Items { get; }
}

public sealed class PurchaseDetailLineViewModel
{
    public PurchaseDetailLineViewModel(PurchaseDetailItemDto dto)
    {
        ProductName = dto.ProductName;
        QuantityText = $"{dto.Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        HasBonus = dto.BonusQuantity > 0m;
        BonusText = dto.BonusQuantity > 0m
            ? $"+{dto.BonusQuantity.ToString("0.####", CultureInfo.InvariantCulture)} reg.{(dto.ProrateBonusIntoCost ? " (prorr.)" : string.Empty)}"
            : null;
        UnitCostText = $"${dto.UnitCost.ToString("N2", CultureInfo.InvariantCulture)}";
        EffectiveCostText = $"${dto.EffectiveUnitCost.ToString("N2", CultureInfo.InvariantCulture)}";
        AppliedCostText = dto.AppliedPurchasePrice.HasValue
            ? $"${dto.AppliedPurchasePrice.Value.ToString("N2", CultureInfo.InvariantCulture)}"
            : EffectiveCostText;
        SalePriceText = $"${dto.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";
        SubtotalText = $"${dto.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public string ProductName { get; }

    public string QuantityText { get; }

    public bool HasBonus { get; }

    public string? BonusText { get; }

    public string UnitCostText { get; }

    public string EffectiveCostText { get; }

    public string AppliedCostText { get; }

    public string SalePriceText { get; }

    public string SubtotalText { get; }
}
