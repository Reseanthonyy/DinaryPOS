using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Quotations.GetQuotations;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Desktop.Features.Quotations;

public sealed partial class CompletedQuotationRowViewModel : ObservableObject
{
    private readonly Func<Guid, Task> _onView;
    private readonly Func<Guid, Task> _onViewSale;

    public CompletedQuotationRowViewModel(
        int rowNumber,
        QuotationListItemDto dto,
        Func<Guid, Task> onView,
        Func<Guid, Task> onViewSale)
    {
        RowNumber = rowNumber;
        Dto = dto;
        _onView = onView;
        _onViewSale = onViewSale;

        CompletedAtDisplay = (dto.CompletedAtUtc ?? dto.UpdatedAtUtc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        CustomerDisplay = string.IsNullOrWhiteSpace(dto.CustomerName) ? "Público en general" : dto.CustomerName;
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        SaleFolioDisplay = string.IsNullOrWhiteSpace(dto.ConvertedSaleFolio) ? "—" : dto.ConvertedSaleFolio;
        CanOpenSale = dto.ConvertedSaleId.HasValue;
        TotalText = $"${dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    public int RowNumber { get; }

    public QuotationListItemDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FolioDisplay => Dto.FolioDisplay;

    public string CompletedAtDisplay { get; }

    public string UserDisplay { get; }

    public string CustomerDisplay { get; }

    public string SaleFolioDisplay { get; }

    public bool CanOpenSale { get; }

    public string TotalText { get; }

    [RelayCommand]
    private Task ViewAsync() => _onView(Id);

    [RelayCommand]
    private Task ViewSaleAsync() => Dto.ConvertedSaleId.HasValue ? _onViewSale(Dto.ConvertedSaleId.Value) : Task.CompletedTask;
}

public sealed partial class CompletedQuotationsViewModel : PageViewModelBase
{
    private readonly GetQuotationsHandler _getQuotations;
    private readonly TimeProvider _timeProvider;

    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;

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
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private string _totalAmountText = "$0.00";

    public CompletedQuotationsViewModel(
        GetQuotationsHandler getQuotations,
        GetQuotationDetailHandler getDetail,
        IToastService toast,
        GetSaleDetailHandler? getSaleDetail = null,
        CancelSaleHandler? cancelSale = null,
        ReturnSaleItemHandler? returnSaleItem = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null,
        TimeProvider? timeProvider = null)
    {
        _getQuotations = getQuotations;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
        SaleDetailModal = new SaleDetailModalViewModel(
            getSaleDetail,
            cancelSale,
            returnSaleItem,
            toast,
            onMutatedAsync: _ => LoadAsync(),
            ticketPrintWorkflow: ticketPrintWorkflow);
        DetailModal = new QuotationDetailModalViewModel(
            getDetail,
            toast,
            ticketPrintWorkflow,
            onViewSaleRequested: saleId => SaleDetailModal.OpenAsync(saleId));
    }

    public override string ModuleKey => "quotations-completed";

    public override string Title => "Concluidas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.CheckCircle;

    public override string StatusLabel => "Activo";

    public PaginationStateViewModel Pagination { get; }

    public QuotationDetailModalViewModel DetailModal { get; }

    public SaleDetailModalViewModel SaleDetailModal { get; }

    public ObservableCollection<CompletedQuotationRowViewModel> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool IsEmpty => !IsLoading && Rows.Count == 0;

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsYearSelected => DatePreset == "year";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public override void OnNavigatedTo()
        => _ = LoadAsync();

    partial void OnSearchTextChanged(string value)
    {
        Pagination.ResetToFirstPage();
        _ = DebouncedLoadAsync();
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

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        if (DatePreset == preset)
        {
            return;
        }

        DatePreset = preset;
        Pagination.ResetToFirstPage();
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var (fromUtc, toUtc) = ReportDateRangeHelper.Resolve(
                _timeProvider.GetLocalNow(),
                DatePreset,
                CustomFromDate,
                CustomToDate);

            var page = await _getQuotations.HandleAsync(
                QuotationStatus.Completed,
                Pagination.ToPageRequest(),
                SearchText,
                fromUtc,
                toUtc);

            if (version != _loadVersion)
            {
                return;
            }

            CompletedCount = page.TotalCount;
            TotalAmountText = $"${page.Items.Sum(i => i.Total).ToString("N2", CultureInfo.InvariantCulture)}";
            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);

            Rows.Clear();
            var startIndex = Math.Max(0, page.FirstItemIndex - 1);
            for (var i = 0; i < page.Items.Count; i++)
            {
                Rows.Add(new CompletedQuotationRowViewModel(
                    startIndex + i + 1,
                    page.Items[i],
                    onView: id => DetailModal.OpenAsync(id),
                    onViewSale: saleId => SaleDetailModal.OpenAsync(saleId)));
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
