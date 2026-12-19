using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.DeleteQuotation;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Quotations.GetQuotations;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Desktop.Features.Quotations;

public sealed partial class PendingQuotationRowViewModel : ObservableObject
{
    private readonly Func<Guid, Task> _onView;
    private readonly Func<Guid, Task> _onEdit;
    private readonly Func<Guid, Task> _onCharge;
    private readonly Action<PendingQuotationRowViewModel> _onDelete;

    public PendingQuotationRowViewModel(
        int rowNumber,
        QuotationListItemDto dto,
        Func<Guid, Task> onView,
        Func<Guid, Task> onEdit,
        Func<Guid, Task> onCharge,
        Action<PendingQuotationRowViewModel> onDelete)
    {
        RowNumber = rowNumber;
        Dto = dto;
        _onView = onView;
        _onEdit = onEdit;
        _onCharge = onCharge;
        _onDelete = onDelete;

        DateTimeDisplay = dto.UpdatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        CustomerDisplay = string.IsNullOrWhiteSpace(dto.CustomerName) ? "Público en general" : dto.CustomerName;
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        ItemsCountText = dto.ItemsCount.ToString(CultureInfo.InvariantCulture);
        TotalText = $"${dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public int RowNumber { get; }

    public QuotationListItemDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateTimeDisplay { get; }

    public string UserDisplay { get; }

    public string CustomerDisplay { get; }

    public string ItemsCountText { get; }

    public string TotalText { get; }

    [RelayCommand]
    private Task ViewAsync() => _onView(Id);

    [RelayCommand]
    private Task EditAsync() => _onEdit(Id);

    [RelayCommand]
    private Task ChargeAsync() => _onCharge(Id);

    [RelayCommand]
    private void RequestDelete() => _onDelete(this);
}

public sealed partial class PendingQuotationsViewModel : PageViewModelBase
{
    private readonly GetQuotationsHandler _getQuotations;
    private readonly DeleteQuotationHandler _deleteQuotation;
    private readonly IToastService _toast;

    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private PendingQuotationRowViewModel? _pendingDeleteRow;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private bool _isDeleteConfirmOpen;

    [ObservableProperty]
    private string _deleteConfirmMessage = string.Empty;

    public PendingQuotationsViewModel(
        GetQuotationsHandler getQuotations,
        GetQuotationDetailHandler getDetail,
        DeleteQuotationHandler deleteQuotation,
        IToastService toast,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null)
    {
        _getQuotations = getQuotations;
        _deleteQuotation = deleteQuotation;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
        DetailModal = new QuotationDetailModalViewModel(
            getDetail,
            toast,
            ticketPrintWorkflow,
            onEditRequested: RequestEditAsync,
            onChargeRequested: RequestChargeAsync);
    }

    public event EventHandler<Guid>? EditRequested;

    public event EventHandler<Guid>? ChargeRequested;

    public override string ModuleKey => "quotations-pending";

    public override string Title => "Cotizaciones";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Quotation;

    public override string StatusLabel => "Activo";

    public PaginationStateViewModel Pagination { get; }

    public QuotationDetailModalViewModel DetailModal { get; }

    public ObservableCollection<PendingQuotationRowViewModel> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool IsEmpty => !IsLoading && Rows.Count == 0;

    public override void OnNavigatedTo()
        => _ = LoadAsync();

    partial void OnSearchTextChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = DebouncedLoadAsync();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var page = await _getQuotations.HandleAsync(
                QuotationStatus.Pending,
                Pagination.ToPageRequest(),
                SearchText);

            if (version != _loadVersion)
            {
                return;
            }

            TotalCount = page.TotalCount;
            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);

            Rows.Clear();
            var startIndex = Math.Max(0, page.FirstItemIndex - 1);
            for (var i = 0; i < page.Items.Count; i++)
            {
                Rows.Add(new PendingQuotationRowViewModel(
                    startIndex + i + 1,
                    page.Items[i],
                    onView: id => DetailModal.OpenAsync(id),
                    onEdit: RequestEditAsync,
                    onCharge: RequestChargeAsync,
                    onDelete: BeginDelete));
            }

            OnPropertyChanged(nameof(HasRows));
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

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteConfirmOpen = false;
        _pendingDeleteRow = null;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (_pendingDeleteRow is null)
        {
            return;
        }

        var row = _pendingDeleteRow;
        CancelDelete();

        var result = await _deleteQuotation.HandleAsync(row.Id);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess($"Cotización {row.FolioDisplay} eliminada.");
        await LoadAsync();
    }

    private void BeginDelete(PendingQuotationRowViewModel row)
    {
        _pendingDeleteRow = row;
        DeleteConfirmMessage = $"¿Eliminar definitivamente la cotización {row.FolioDisplay} ({row.CustomerDisplay} · {row.TotalText})?";
        IsDeleteConfirmOpen = true;
    }

    private Task RequestEditAsync(Guid quotationId)
    {
        EditRequested?.Invoke(this, quotationId);
        return Task.CompletedTask;
    }

    private Task RequestChargeAsync(Guid quotationId)
    {
        ChargeRequested?.Invoke(this, quotationId);
        return Task.CompletedTask;
    }

    private async Task DebouncedLoadAsync()
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;
        try
        {
            await Task.Delay(220, cts.Token);
            if (!cts.Token.IsCancellationRequested)
            {
                await LoadAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
