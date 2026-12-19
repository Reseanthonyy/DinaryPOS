using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;

namespace DinaryPOS.Desktop.Features.CashRegister;

public sealed partial class CashRegisterCutRowViewModel : ObservableObject
{
    private readonly Func<CashRegisterCutRowViewModel, Task> _onViewDetail;
    private readonly Func<CashRegisterCutRowViewModel, Task> _onCloseCut;

    public CashRegisterCutRowViewModel(
        CashRegisterCutListItemDto dto,
        Func<CashRegisterCutRowViewModel, Task> onViewDetail,
        Func<CashRegisterCutRowViewModel, Task> onCloseCut)
    {
        Dto = dto;
        _onViewDetail = onViewDetail;
        _onCloseCut = onCloseCut;
    }

    public CashRegisterCutListItemDto Dto { get; }

    public Guid ShiftId => Dto.ShiftId;

    public string FolioDisplay => Dto.FolioDisplay;

    public string OpenedAtDisplay => Dto.OpenedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string ClosedAtDisplay => Dto.ClosedAtUtc.HasValue
        ? Dto.ClosedAtUtc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
        : "—";

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName) ? "—" : Dto.UserName;

    public string OpeningFundText => $"${Dto.OpeningFund.ToString("N2", CultureInfo.InvariantCulture)}";

    public string ExpectedCashText => CurrencyFormatting.FormatSignedCurrency(Dto.Expected.Cash);

    public string ExpectedCardText => CurrencyFormatting.FormatSignedCurrency(Dto.Expected.Card);

    public string ExpectedTransferText => CurrencyFormatting.FormatSignedCurrency(Dto.Expected.Transfer);

    public string ExpectedTotalText => CurrencyFormatting.FormatSignedCurrency(Dto.Expected.Total);

    public string CountedTotalText => Dto.Counted is not null
        ? CurrencyFormatting.FormatSignedCurrency(Dto.Counted.Total)
        : "—";

    public string CashDifferenceText => Dto.Difference is not null
        ? CurrencyFormatting.FormatSignedCurrency(Dto.Difference.Cash)
        : "—";

    public string CardDifferenceText => Dto.Difference is not null
        ? CurrencyFormatting.FormatSignedCurrency(Dto.Difference.Card)
        : "—";

    public bool IsCashDifferenceNegative => Dto.Difference is { Cash: < 0m };

    public bool IsCardDifferenceNegative => Dto.Difference is { Card: < 0m };

    public bool IsOpen => Dto.Status == CashRegisterShiftStatus.Open;

    [RelayCommand]
    private Task ViewDetailAsync() => _onViewDetail(this);

    [RelayCommand]
    private Task CloseCutAsync() => _onCloseCut(this);
}

public sealed partial class CashRegisterViewModel : PageViewModelBase
{
    private readonly GetCashRegisterCutsHandler _getCuts;
    private readonly GetCashRegisterCutDetailHandler _getCutDetail;
    private readonly IToastService _toast;

    private int _loadVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpenTab))]
    [NotifyPropertyChangedFor(nameof(IsClosedTab))]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    [NotifyPropertyChangedFor(nameof(HasCurrentRows))]
    private string _activeTab = "open";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    private bool _isLoading;

    public CashRegisterViewModel(
        GetCashRegisterCutsHandler getCuts,
        GetCashRegisterCutDetailHandler getCutDetail,
        CloseCashRegisterHandler closeCashRegister,
        IToastService toast,
        GetSaleDetailHandler? getSaleDetail = null,
        CancelSaleHandler? cancelSale = null,
        ReturnSaleItemHandler? returnSaleItem = null,
        GetPurchaseDetailHandler? getPurchaseDetail = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null)
    {
        _getCuts = getCuts;
        _getCutDetail = getCutDetail;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadClosedTabAsync(), defaultPageSize: 25);
        CutModal = new CashRegisterCutModalViewModel(
            closeCashRegister,
            toast,
            onClosedAsync: _ => LoadActiveTabAsync(),
            getCutDetail: getCutDetail,
            getSaleDetail: getSaleDetail,
            cancelSale: cancelSale,
            returnSaleItem: returnSaleItem,
            getPurchaseDetail: getPurchaseDetail,
            onShiftDataChangedAsync: LoadActiveTabAsync,
            ticketPrintWorkflow: ticketPrintWorkflow);
    }

    public override string ModuleKey => "cash-register";

    public override string Title => "Cortes de Caja";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.CashRegister;

    public override string StatusLabel => "Activo";

    public PaginationStateViewModel Pagination { get; }

    public CashRegisterCutModalViewModel CutModal { get; }

    public ObservableCollection<CashRegisterCutRowViewModel> OpenShifts { get; } = [];

    public ObservableCollection<CashRegisterCutRowViewModel> ClosedShifts { get; } = [];

    public bool IsOpenTab => ActiveTab == "open";

    public bool IsClosedTab => ActiveTab == "closed";

    public bool HasCurrentRows => IsOpenTab ? OpenShifts.Count > 0 : ClosedShifts.Count > 0;

    public bool IsCurrentEmpty => !IsLoading && !HasCurrentRows;

    public override void OnNavigatedTo()
    {
        _ = LoadActiveTabAsync();
    }

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (ActiveTab == tab)
        {
            return;
        }

        ActiveTab = tab;
        _ = LoadActiveTabAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadActiveTabAsync();

    public Task LoadActiveTabAsync()
        => IsOpenTab ? LoadOpenTabAsync() : LoadClosedTabAsync();

    private async Task LoadOpenTabAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var list = await _getCuts.GetOpenAsync();
            if (version != _loadVersion)
            {
                return;
            }

            OpenShifts.Clear();
            foreach (var item in list)
            {
                OpenShifts.Add(new CashRegisterCutRowViewModel(
                    item,
                    row => OpenModalForShiftAsync(row.ShiftId, closingMode: false),
                    row => OpenModalForShiftAsync(row.ShiftId, closingMode: true)));
            }

            OnPropertyChanged(nameof(HasCurrentRows));
            OnPropertyChanged(nameof(IsCurrentEmpty));
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task LoadClosedTabAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var page = await _getCuts.GetClosedPageAsync(Pagination.ToPageRequest());
            if (version != _loadVersion)
            {
                return;
            }

            ClosedShifts.Clear();
            foreach (var item in page.Items)
            {
                ClosedShifts.Add(new CashRegisterCutRowViewModel(
                    item,
                    row => OpenModalForShiftAsync(row.ShiftId, closingMode: false),
                    _ => Task.CompletedTask));
            }

            Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
            OnPropertyChanged(nameof(HasCurrentRows));
            OnPropertyChanged(nameof(IsCurrentEmpty));
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task OpenModalForShiftAsync(Guid shiftId, bool closingMode)
    {
        var detail = await _getCutDetail.HandleAsync(shiftId);
        if (detail is null)
        {
            _toast.ShowError("No se encontró el detalle de la caja seleccionada.");
            return;
        }

        CutModal.OpenDetail(detail, startInClosingMode: closingMode);
    }
}
