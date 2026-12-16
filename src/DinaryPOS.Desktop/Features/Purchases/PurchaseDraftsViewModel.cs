using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Purchases;

public sealed partial class PurchaseDraftsViewModel : PageViewModelBase
{
    private readonly GetPurchasesHandler _getPurchases;
    private readonly DeletePurchaseDraftHandler _deleteDraft;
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

    public PurchaseDraftsViewModel(
        GetPurchasesHandler getPurchases,
        GetPurchaseDetailHandler getPurchaseDetail,
        DeletePurchaseDraftHandler deleteDraft,
        IToastService toast)
    {
        _getPurchases = getPurchases;
        _deleteDraft = deleteDraft;
        _toast = toast;
        DetailModal = new PurchaseDetailDialogViewModel(
            getPurchaseDetail,
            toast,
            onEditDraft: id => EditDraftRequested?.Invoke(this, id));
        DetailModal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PurchaseDetailDialogViewModel.SelectedDetail)
                or nameof(PurchaseDetailDialogViewModel.IsDetailOpen))
            {
                OnPropertyChanged(e.PropertyName);
            }
        };
    }

    public PurchaseDetailDialogViewModel DetailModal { get; }

    public PurchaseDetailModalViewModel? SelectedDetail => DetailModal.SelectedDetail;

    public override string ModuleKey => "purchases-drafts";

    public override string Title => "Agregar compras";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Purchases;

    public override string StatusLabel => "Activo";

    public ObservableCollection<PurchaseDraftRowViewModel> Drafts { get; } = [];

    public bool HasDrafts => Drafts.Count > 0;

    public bool IsEmpty => !IsLoading && Drafts.Count == 0;

    public bool IsDetailOpen => DetailModal.IsDetailOpen;

    public event EventHandler? NewPurchaseRequested;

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
            var items = await _getPurchases.GetDraftsAsync(SearchText);
            if (version != _loadVersion)
            {
                return;
            }

            Drafts.Clear();
            foreach (var item in items)
            {
                Drafts.Add(new PurchaseDraftRowViewModel(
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
    private void NewPurchase() => NewPurchaseRequested?.Invoke(this, EventArgs.Empty);

    private Task OpenDetailAsync(Guid purchaseId)
        => DetailModal.OpenAsync(purchaseId);

    [RelayCommand]
    private void CloseDetail() => DetailModal.CloseDetail();

    [RelayCommand]
    private void EditFromDetail() => DetailModal.EditDraftCommand.Execute(null);

    private void RequestDelete(PurchaseSummaryDto dto)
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

public sealed class PurchaseDraftRowViewModel
{
    public PurchaseDraftRowViewModel(
        PurchaseSummaryDto dto,
        Func<Guid, Task> onViewDetail,
        Action<Guid> onEdit,
        Action<PurchaseSummaryDto> onDelete)
    {
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
        EditCommand = new RelayCommand(() => onEdit(Dto.Id));
        DeleteCommand = new RelayCommand(() => onDelete(Dto));
    }

    public PurchaseSummaryDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateDisplay => Dto.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string SupplierDisplay => string.IsNullOrWhiteSpace(Dto.SupplierName)
        ? "Sin proveedor"
        : Dto.SupplierName;

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? $"1 prod. ({Dto.TotalUnitsReceived.ToString("0.####", CultureInfo.InvariantCulture)} u.)"
        : $"{Dto.ItemsCount} prod. ({Dto.TotalUnitsReceived.ToString("0.####", CultureInfo.InvariantCulture)} u.)";

    public string TotalText => $"${Dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public IAsyncRelayCommand ViewDetailCommand { get; }

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
