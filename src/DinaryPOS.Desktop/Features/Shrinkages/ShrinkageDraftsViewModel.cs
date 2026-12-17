using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Shrinkages.CompleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Shrinkages;

public sealed partial class ShrinkageDraftsViewModel : PageViewModelBase
{
    private readonly GetShrinkagesHandler _getShrinkages;
    private readonly GetShrinkageDetailHandler _getShrinkageDetail;
    private readonly CompleteShrinkageDraftHandler _completeDraft;
    private readonly DeleteShrinkageDraftHandler _deleteDraft;
    private readonly IToastService _toast;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private Guid? _pendingDeleteId;
    private Guid? _pendingCompleteId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isDeleteConfirmOpen;

    [ObservableProperty]
    private string _pendingDeleteLabel = string.Empty;

    [ObservableProperty]
    private bool _isCompleteConfirmOpen;

    [ObservableProperty]
    private string _pendingCompleteLabel = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private ShrinkageDetailModalViewModel? _selectedDetail;

    public ShrinkageDraftsViewModel(
        GetShrinkagesHandler getShrinkages,
        GetShrinkageDetailHandler getShrinkageDetail,
        CompleteShrinkageDraftHandler completeDraft,
        DeleteShrinkageDraftHandler deleteDraft,
        IToastService toast)
    {
        _getShrinkages = getShrinkages;
        _getShrinkageDetail = getShrinkageDetail;
        _completeDraft = completeDraft;
        _deleteDraft = deleteDraft;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "shrinkages-drafts";

    public override string Title => "Mermas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Shrinkage;

    public override string StatusLabel => "Activo";

    public ObservableCollection<ShrinkageDraftRowViewModel> Drafts { get; } = [];

    public bool HasDrafts => Drafts.Count > 0;

    public bool IsEmpty => !IsLoading && Drafts.Count == 0;

    public bool IsDetailOpen => SelectedDetail is not null;

    public event EventHandler? NewShrinkageRequested;

    public event EventHandler<Guid>? EditDraftRequested;

    public event EventHandler? DraftCompleted;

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
            var pageRequest = Pagination.ToPageRequest();
            var result = await _getShrinkages.GetDraftsPageAsync(pageRequest, SearchText, cts.Token);
            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            var page = result.Page;
            var offset = page.PageSize is > 0 ? (page.PageNumber - 1) * page.PageSize.Value : 0;

            Drafts.Clear();
            for (var i = 0; i < page.Items.Count; i++)
            {
                Drafts.Add(new ShrinkageDraftRowViewModel(
                    rowNumber: offset + i + 1,
                    dto: page.Items[i],
                    onViewDetail: OpenDetailAsync,
                    onEdit: id => EditDraftRequested?.Invoke(this, id),
                    onComplete: RequestComplete,
                    onDelete: RequestDelete));
            }

            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
            OnPropertyChanged(nameof(HasDrafts));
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

    [RelayCommand]
    private void NewShrinkage() => NewShrinkageRequested?.Invoke(this, EventArgs.Empty);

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

    private void RequestComplete(ShrinkageSummaryDto dto)
    {
        _pendingCompleteId = dto.Id;
        PendingCompleteLabel = dto.FolioDisplay;
        IsCompleteConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelComplete()
    {
        IsCompleteConfirmOpen = false;
        _pendingCompleteId = null;
        PendingCompleteLabel = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmCompleteAsync()
    {
        if (!_pendingCompleteId.HasValue)
        {
            return;
        }

        var id = _pendingCompleteId.Value;
        CancelComplete();

        var result = await _completeDraft.HandleAsync(id);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess($"Merma {result.Value.FolioDisplay} concluida. Se descontaron {result.Value.ItemsCount} producto(s).");
        DraftCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void RequestDelete(ShrinkageSummaryDto dto)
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

public sealed class ShrinkageDraftRowViewModel
{
    public ShrinkageDraftRowViewModel(
        int rowNumber,
        ShrinkageSummaryDto dto,
        Func<Guid, Task> onViewDetail,
        Action<Guid> onEdit,
        Action<ShrinkageSummaryDto> onComplete,
        Action<ShrinkageSummaryDto> onDelete)
    {
        RowNumber = rowNumber;
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
        EditCommand = new RelayCommand(() => onEdit(Dto.Id));
        CompleteCommand = new RelayCommand(() => onComplete(Dto));
        DeleteCommand = new RelayCommand(() => onDelete(Dto));
    }

    public int RowNumber { get; }

    public ShrinkageSummaryDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public string UpdatedDateDisplay => Dto.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string NotesDisplay => string.IsNullOrWhiteSpace(Dto.Notes)
        ? "Sin nota"
        : Dto.Notes;

    public string ItemsDisplay => Dto.ItemsCount == 1
        ? $"1 prod. ({ShrinkageFormatting.FormatQuantity(Dto.TotalUnits)} u.)"
        : $"{Dto.ItemsCount} prod. ({ShrinkageFormatting.FormatQuantity(Dto.TotalUnits)} u.)";

    public string TotalCostText => $"${Dto.TotalCost.ToString("N2", CultureInfo.InvariantCulture)}";

    public IAsyncRelayCommand ViewDetailCommand { get; }

    public IRelayCommand EditCommand { get; }

    public IRelayCommand CompleteCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
