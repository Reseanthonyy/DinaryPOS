using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Shrinkage.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Shrinkage;

public sealed partial class ShrinkageDraftRowViewModel : ObservableObject
{
    private readonly Action<ShrinkageDraftRowViewModel> _onViewDetail;
    private readonly Action<ShrinkageDraftRowViewModel> _onEdit;
    private readonly Action<ShrinkageDraftRowViewModel> _onDelete;

    public ShrinkageDraftRowViewModel(
        ShrinkageSummaryDto dto,
        Action<ShrinkageDraftRowViewModel> onViewDetail,
        Action<ShrinkageDraftRowViewModel> onEdit,
        Action<ShrinkageDraftRowViewModel> onDelete)
    {
        Dto = dto;
        _onViewDetail = onViewDetail;
        _onEdit = onEdit;
        _onDelete = onDelete;
    }

    public ShrinkageSummaryDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => Dto.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? "1 producto"
        : $"{Dto.ItemsCount} productos";

    public string UnitsDisplay => $"{Dto.TotalUnits.ToString("0.####", CultureInfo.InvariantCulture)} uds.";

    public string CostLossText => $"${Dto.TotalCostLoss:N2}";

    [RelayCommand]
    private void ViewDetail() => _onViewDetail(this);

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private void RequestDelete() => _onDelete(this);
}

public sealed record ShrinkageDetailItemRowViewModel(ShrinkageDetailItemDto Dto)
{
    public string BarcodeDisplay => string.IsNullOrWhiteSpace(Dto.BarcodeSnapshot) ? "—" : Dto.BarcodeSnapshot;

    public string ProductName => Dto.ProductName;

    public string SupplierDisplay => string.IsNullOrWhiteSpace(Dto.SupplierNameSnapshot) ? "Sin proveedor" : Dto.SupplierNameSnapshot;

    public string QuantityDisplay => $"{Dto.Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {Dto.UnitSymbol}";

    public string UnitCostText => $"${Dto.UnitCostSnapshot:N2}";

    public string TotalCostLossText => $"${Dto.TotalCostLoss:N2}";

    public string UnitSalePriceText => $"${Dto.UnitSalePriceSnapshot:N2}";

    public bool IsDeletedProduct => !Dto.IsProductActive;
}

public sealed partial class ShrinkageDraftsViewModel : PageViewModelBase
{
    private readonly GetShrinkagesHandler _getShrinkages;
    private readonly DeleteShrinkageDraftHandler _deleteDraft;
    private readonly IToastService _toast;
    private int _loadVersion;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDeleteConfirmOpen))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmTitle))]
    private ShrinkageDraftRowViewModel? _pendingDelete;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailModalOpen))]
    private ShrinkageDetailDto? _selectedDetail;

    public ShrinkageDraftsViewModel(
        GetShrinkagesHandler getShrinkages,
        DeleteShrinkageDraftHandler deleteDraft,
        IToastService toast)
    {
        _getShrinkages = getShrinkages;
        _deleteDraft = deleteDraft;
        _toast = toast;
    }

    public event EventHandler? NewShrinkageRequested;

    public event EventHandler<Guid>? EditDraftRequested;

    public override string ModuleKey => "shrinkage-drafts";

    public override string Title => "Generar merma";

    public override string Subtitle => "Borradores de merma guardados pendientes de concluir.";

    public override string IconData => AppIcons.Shrinkage;

    public ObservableCollection<ShrinkageDraftRowViewModel> Drafts { get; } = [];

    public ObservableCollection<ShrinkageDetailItemRowViewModel> DetailItems { get; } = [];

    public bool HasDrafts => Drafts.Count > 0;

    public bool IsEmpty => !IsLoading && Drafts.Count == 0;

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public bool IsDetailModalOpen => SelectedDetail is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar borrador {PendingDelete.FolioDisplay}?";

    public string DetailDateDisplay => SelectedDetail is null
        ? string.Empty
        : SelectedDetail.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string DetailCostLossText => SelectedDetail is null
        ? "$0.00"
        : $"${SelectedDetail.TotalCostLoss:N2}";

    public string DetailSaleLossText => SelectedDetail is null
        ? "$0.00"
        : $"${SelectedDetail.TotalSaleValueLoss:N2}";

    public override void OnNavigatedTo() => _ = LoadDraftsAsync();

    partial void OnSearchTextChanged(string value) => _ = LoadDraftsAsync();

    [RelayCommand]
    private void NewShrinkage() => NewShrinkageRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void CloseDetail()
    {
        SelectedDetail = null;
        DetailItems.Clear();
    }

    [RelayCommand]
    private void CancelDelete() => PendingDelete = null;

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var target = PendingDelete;
        if (target is null)
        {
            return;
        }

        var result = await _deleteDraft.HandleAsync(target.Id);
        PendingDelete = null;
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess($"Borrador {target.FolioDisplay} eliminado.");
        await LoadDraftsAsync();
    }

    public async Task LoadDraftsAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            var rows = await _getShrinkages.GetDraftsAsync(SearchText);
            if (version != _loadVersion)
            {
                return;
            }

            Drafts.Clear();
            foreach (var dto in rows)
            {
                Drafts.Add(new ShrinkageDraftRowViewModel(
                    dto,
                    row => _ = OpenDetailAsync(row.Id),
                    row => EditDraftRequested?.Invoke(this, row.Id),
                    row => PendingDelete = row));
            }

            OnPropertyChanged(nameof(HasDrafts));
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
            _toast.ShowError("No se encontró el borrador seleccionado.");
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
}
