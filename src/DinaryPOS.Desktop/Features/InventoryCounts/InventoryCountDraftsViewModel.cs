using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public sealed partial class InventoryCountDraftsViewModel : PageViewModelBase
{
    private readonly GetInventoryCountsHandler _getInventoryCounts;
    private readonly DeleteInventoryCountDraftHandler _deleteDraft;
    private readonly IToastService _toast;
    private int _loadVersion;
    private Guid? _pendingDeleteId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isDeleteConfirmOpen;

    [ObservableProperty]
    private string _pendingDeleteLabel = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private InventoryCountDetailModalViewModel? _selectedDetail;

    public InventoryCountDraftsViewModel(
        GetInventoryCountsHandler getInventoryCounts,
        DeleteInventoryCountDraftHandler deleteDraft,
        IToastService toast)
    {
        _getInventoryCounts = getInventoryCounts;
        _deleteDraft = deleteDraft;
        _toast = toast;
    }

    public override string ModuleKey => "inventory-counts-drafts";

    public override string Title => "Inventarios";

    public override string Subtitle => "Conteos guardados en borrador listos para continuar o concluir.";

    public override string IconData => AppIcons.InventoryCount;

    public override string StatusLabel => "Activo";

    public ObservableCollection<InventoryCountDraftRowViewModel> Drafts { get; } = [];

    public bool HasDrafts => Drafts.Count > 0;

    public bool IsEmpty => !IsLoading && Drafts.Count == 0;

    public bool IsDetailOpen => SelectedDetail is not null;

    public event EventHandler? NewCountRequested;

    public event EventHandler<Guid>? EditDraftRequested;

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
            var items = await _getInventoryCounts.GetDraftsAsync(SearchText);
            if (version != _loadVersion)
            {
                return;
            }

            Drafts.Clear();
            foreach (var item in items)
            {
                Drafts.Add(new InventoryCountDraftRowViewModel(
                    item,
                    onViewDetail: OpenDetailAsync,
                    onEdit: id => EditDraftRequested?.Invoke(this, id),
                    onDelete: RequestDelete));
            }

            OnPropertyChanged(nameof(HasDrafts));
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

    [RelayCommand]
    private void NewCount() => NewCountRequested?.Invoke(this, EventArgs.Empty);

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

    [RelayCommand]
    private void EditFromDetail()
    {
        if (SelectedDetail is null)
        {
            return;
        }

        var id = SelectedDetail.Dto.Id;
        SelectedDetail = null;
        EditDraftRequested?.Invoke(this, id);
    }

    private void RequestDelete(InventoryCountSummaryDto dto)
    {
        _pendingDeleteId = dto.Id;
        PendingDeleteLabel = dto.FolioDisplay;
        IsDeleteConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteConfirmOpen = false;
        _pendingDeleteId = null;
        PendingDeleteLabel = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (!_pendingDeleteId.HasValue)
        {
            return;
        }

        var id = _pendingDeleteId.Value;
        var folio = PendingDeleteLabel;
        CancelDelete();

        var result = await _deleteDraft.HandleAsync(id);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        await LoadAsync();
        _toast.ShowSuccess($"Se eliminó el borrador {folio}.");
    }
}

public sealed class InventoryCountDraftRowViewModel
{
    public InventoryCountDraftRowViewModel(
        InventoryCountSummaryDto dto,
        Func<Guid, Task> onViewDetail,
        Action<Guid> onEdit,
        Action<InventoryCountSummaryDto> onDelete)
    {
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
        EditCommand = new RelayCommand(() => onEdit(Dto.Id));
        DeleteCommand = new RelayCommand(() => onDelete(Dto));
    }

    public InventoryCountSummaryDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => Dto.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string NotesDisplay => string.IsNullOrWhiteSpace(Dto.Notes)
        ? "Sin nota"
        : Dto.Notes;

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? "1 producto"
        : $"{Dto.ItemsCount} productos";

    public string NetDifferenceText => InventoryCountFormatting.FormatSignedUnits(Dto.NetUnitDifference);

    public bool IsPositiveNet => Dto.NetUnitDifference > 0m;

    public bool IsNegativeNet => Dto.NetUnitDifference < 0m;

    public bool IsZeroNet => Dto.NetUnitDifference == 0m;

    public IAsyncRelayCommand ViewDetailCommand { get; }

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
