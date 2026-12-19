using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Desktop.Features.CashRegister;

public sealed record CashRegisterReconciliationRow(
    string Label,
    string CashText,
    string CardText,
    string TransferText,
    string TotalText,
    bool IsPositive = false,
    bool IsNegative = false,
    bool IsSummary = false,
    bool IsDifference = false,
    bool IsDifferenceNegative = false,
    string? ActionLabel = null,
    IRelayCommand? ActionCommand = null)
{
    public bool HasAction => ActionCommand is not null && !string.IsNullOrWhiteSpace(ActionLabel);
}

public sealed class CashRegisterMovementRowViewModel
{
    public CashRegisterMovementRowViewModel(
        CashRegisterMovementDto dto,
        Func<Guid, Task>? onViewPurchaseDetail = null)
    {
        Dto = dto;
        TimeText = dto.OccurredAtUtc.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
        AmountText = $"${dto.Amount.ToString("N2", CultureInfo.InvariantCulture)}";
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        var channelLabel = dto.PaymentChannel switch
        {
            CashPaymentChannel.Card => "Tarjeta",
            CashPaymentChannel.Transfer => "Transferencia",
            _ => "Efectivo",
        };
        TagDisplay = dto.Type switch
        {
            CashRegisterMovementType.CashWithdrawal when dto.WithdrawalReason == CashWithdrawalReason.PurchasePayment &&
                !string.IsNullOrWhiteSpace(dto.PurchaseFolioSnapshot) => $"Compra {dto.PurchaseFolioSnapshot}",
            CashRegisterMovementType.CashWithdrawal when dto.WithdrawalReason == CashWithdrawalReason.OperatingExpense =>
                string.IsNullOrWhiteSpace(dto.ExpenseCategoryNameSnapshot) ? "Gasto" : $"Gasto · {dto.ExpenseCategoryNameSnapshot}",
            CashRegisterMovementType.CashWithdrawal => "Retiro general",
            CashRegisterMovementType.SaleRefund when !string.IsNullOrWhiteSpace(dto.SaleFolioSnapshot) =>
                $"{channelLabel} · {dto.SaleFolioSnapshot}",
            _ => channelLabel,
        };

        CanViewPurchaseDetail = dto.Type == CashRegisterMovementType.CashWithdrawal
            && dto.WithdrawalReason == CashWithdrawalReason.PurchasePayment
            && dto.PurchaseId.HasValue
            && onViewPurchaseDetail is not null;

        ViewPurchaseDetailCommand = CanViewPurchaseDetail
            ? new AsyncRelayCommand(() => onViewPurchaseDetail!(dto.PurchaseId!.Value))
            : null;
    }

    public CashRegisterMovementDto Dto { get; }

    public string TimeText { get; }

    public string Concept => Dto.Concept;

    public string? Notes => Dto.Notes;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string TagDisplay { get; }

    public string UserDisplay { get; }

    public string AmountText { get; }

    public bool CanViewPurchaseDetail { get; }

    public IRelayCommand? ViewPurchaseDetailCommand { get; }
}

public sealed class CashRegisterSettledSaleRowViewModel
{
    public CashRegisterSettledSaleRowViewModel(
        CashRegisterSettledSaleDto dto,
        Func<Guid, Task> onViewDetail)
    {
        Dto = dto;
        DateTimeDisplay = dto.SoldAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        CustomerDisplay = string.IsNullOrWhiteSpace(dto.CustomerName)
            ? "Público en general"
            : dto.CustomerName;
        PaymentMethodDisplay = dto.PaymentMethod switch
        {
            PaymentMethod.Card => "Tarjeta",
            PaymentMethod.Transfer => "Transferencia",
            PaymentMethod.Mixed => "Mixto",
            _ => "Efectivo",
        };
        IsCancelled = dto.Status == SaleStatus.Cancelled;
        HasPartialReturn = !IsCancelled && dto.RefundedAmount > 0m;
        HasRefundedAmount = dto.RefundedAmount > 0m;
        SettledAmountText = $"${dto.SettledAmount.ToString("N2", CultureInfo.InvariantCulture)}";
        RefundedAmountText = $"Devuelto: -${dto.RefundedAmount.ToString("N2", CultureInfo.InvariantCulture)}";
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(dto.Id));
    }

    public CashRegisterSettledSaleDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FolioDisplay => Dto.FolioDisplay;

    public string DateTimeDisplay { get; }

    public string CustomerDisplay { get; }

    public string PaymentMethodDisplay { get; }

    public bool IsCancelled { get; }

    public bool HasPartialReturn { get; }

    public bool HasRefundedAmount { get; }

    public string SettledAmountText { get; }

    public string RefundedAmountText { get; }

    public IRelayCommand ViewDetailCommand { get; }
}

public sealed partial class CashRegisterCutModalViewModel : ObservableObject
{
    private readonly CloseCashRegisterHandler _closeCashRegister;
    private readonly GetCashRegisterCutDetailHandler? _getCutDetail;
    private readonly GetPurchaseDetailHandler? _getPurchaseDetail;
    private readonly IToastService _toast;
    private readonly Func<CashRegisterCutDetailDto, Task>? _onClosedAsync;
    private readonly Func<Task>? _onShiftDataChangedAsync;
    private readonly ITicketPrintWorkflowService? _ticketPrintWorkflow;
    private readonly List<CashRegisterSettledSaleRowViewModel> _allSettledSales = [];

    private CashRegisterCutDetailDto? _detail;

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnlyView))]
    [NotifyPropertyChangedFor(nameof(CanSwitchToClose))]
    [NotifyPropertyChangedFor(nameof(ModalTitle))]
    private bool _isClosingMode;

    [ObservableProperty]
    private bool _isSubmitting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSwitchToClose))]
    private bool _isOpenShift;

    [ObservableProperty]
    private string _folioDisplay = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _userDisplay = "—";

    [ObservableProperty]
    private string _openedAtDisplay = string.Empty;

    [ObservableProperty]
    private string _closedAtDisplay = "En curso";

    [ObservableProperty]
    private string _closingNotesDisplay = string.Empty;

    [ObservableProperty]
    private bool _hasClosingNotes;

    [ObservableProperty]
    private string _countedCashInputText = string.Empty;

    [ObservableProperty]
    private string _countedCardInputText = "0.00";

    [ObservableProperty]
    private string _countedTransferInputText = "0.00";

    [ObservableProperty]
    private string _closingNotesInput = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    [ObservableProperty]
    private string _countedTotalText = "$0.00";

    [ObservableProperty]
    private string _liveDifferenceCashText = "$0.00";

    [ObservableProperty]
    private string _liveDifferenceCardText = "$0.00";

    [ObservableProperty]
    private string _liveDifferenceTransferText = "$0.00";

    [ObservableProperty]
    private string _liveDifferenceTotalText = "$0.00";

    [ObservableProperty]
    private bool _isLiveDifferenceNegative;

    [ObservableProperty]
    private bool _isLiveDifferenceBalanced = true;

    [ObservableProperty]
    private bool _isSettledSalesOpen;

    [ObservableProperty]
    private string _settledSalesSearchText = string.Empty;

    [ObservableProperty]
    private bool _printCutOnClose;

    public CashRegisterCutModalViewModel(
        CloseCashRegisterHandler closeCashRegister,
        IToastService toast,
        Func<CashRegisterCutDetailDto, Task>? onClosedAsync = null,
        GetCashRegisterCutDetailHandler? getCutDetail = null,
        GetSaleDetailHandler? getSaleDetail = null,
        CancelSaleHandler? cancelSale = null,
        ReturnSaleItemHandler? returnSaleItem = null,
        GetPurchaseDetailHandler? getPurchaseDetail = null,
        Func<Task>? onShiftDataChangedAsync = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null)
    {
        _closeCashRegister = closeCashRegister;
        _toast = toast;
        _onClosedAsync = onClosedAsync;
        _getCutDetail = getCutDetail;
        _getPurchaseDetail = getPurchaseDetail;
        _onShiftDataChangedAsync = onShiftDataChangedAsync;
        _ticketPrintWorkflow = ticketPrintWorkflow;

        SaleDetailModal = new SaleDetailModalViewModel(
            getSaleDetail,
            cancelSale,
            returnSaleItem,
            toast,
            onMutatedAsync: _ => RefreshCurrentShiftDetailAsync(),
            ticketPrintWorkflow: ticketPrintWorkflow);
        PurchaseDetailModal = new PurchaseDetailDialogViewModel(getPurchaseDetail, toast);
    }

    public SaleDetailModalViewModel SaleDetailModal { get; }

    public PurchaseDetailDialogViewModel PurchaseDetailModal { get; }

    public ObservableCollection<CashRegisterReconciliationRow> SummaryRows { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> DepositsList { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> RefundsList { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> WithdrawalsList { get; } = [];

    public ObservableCollection<CashRegisterSettledSaleRowViewModel> FilteredSettledSales { get; } = [];

    public int TotalSettledSalesCount => _allSettledSales.Count;

    public int VisibleSettledSalesCount => FilteredSettledSales.Count;

    public bool HasFilteredSettledSales => FilteredSettledSales.Count > 0;

    public bool IsFilteredSettledSalesEmpty => IsSettledSalesOpen && FilteredSettledSales.Count == 0;

    public string SettledSalesModalTitle => $"Ventas liquidadas · {FolioDisplay}";

    public string SettledSalesFooterSummary
    {
        get
        {
            var settledTotal = FilteredSettledSales.Sum(r => r.Dto.SettledAmount);
            return $"Mostrando {VisibleSettledSalesCount} de {TotalSettledSalesCount} {(TotalSettledSalesCount == 1 ? "ticket" : "tickets")} · Cobrado: ${settledTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        }
    }

    public bool HasDeposits => DepositsList.Count > 0;

    public bool HasRefunds => RefundsList.Count > 0;

    public bool HasWithdrawals => WithdrawalsList.Count > 0;

    public bool IsReadOnlyView => !IsClosingMode;

    public bool CanSwitchToClose => IsOpenShift && !IsClosingMode;

    public bool CanPrintCut => _ticketPrintWorkflow is not null;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string ModalTitle => IsClosingMode
        ? $"Corte de caja {FolioDisplay}"
        : $"Detalle de corte {FolioDisplay}";

    public void OpenDetail(CashRegisterCutDetailDto detail, bool startInClosingMode)
    {
        IsSettledSalesOpen = false;
        SettledSalesSearchText = string.Empty;
        SaleDetailModal.CloseDetail();
        PurchaseDetailModal.CloseDetail();

        IsClosingMode = detail.Status == CashRegisterShiftStatus.Open && startInClosingMode;
        PrintCutOnClose = false;
        PopulateFromDetail(detail);

        CountedCashInputText = detail.ExpectedTotal.Cash.ToString("0.00", CultureInfo.InvariantCulture);
        CountedCardInputText = detail.ExpectedTotal.Card.ToString("0.00", CultureInfo.InvariantCulture);
        CountedTransferInputText = detail.ExpectedTotal.Transfer.ToString("0.00", CultureInfo.InvariantCulture);
        ClosingNotesInput = string.Empty;
        RecalculateLiveDifferences();

        OnPropertyChanged(nameof(ModalTitle));
        IsOpen = true;
    }

    partial void OnCountedCashInputTextChanged(string value) => RecalculateLiveDifferences();

    partial void OnCountedCardInputTextChanged(string value) => RecalculateLiveDifferences();

    partial void OnCountedTransferInputTextChanged(string value) => RecalculateLiveDifferences();

    partial void OnSettledSalesSearchTextChanged(string value) => ApplySettledSalesFilter();

    partial void OnIsSettledSalesOpenChanged(bool value) => OnPropertyChanged(nameof(IsFilteredSettledSalesEmpty));

    [RelayCommand]
    private void OpenSettledSales()
    {
        if (_allSettledSales.Count == 0)
        {
            return;
        }

        SettledSalesSearchText = string.Empty;
        ApplySettledSalesFilter();
        IsSettledSalesOpen = true;
        OnPropertyChanged(nameof(SettledSalesModalTitle));
    }

    [RelayCommand]
    private void CloseSettledSales() => IsSettledSalesOpen = false;

    [RelayCommand]
    private void SwitchToCloseMode()
    {
        if (IsOpenShift)
        {
            ErrorMessage = null;
            PrintCutOnClose = false;
            IsClosingMode = true;
            RecalculateLiveDifferences();
        }
    }

    [RelayCommand]
    private async Task PrintCutAsync()
    {
        if (_detail is null || _ticketPrintWorkflow is null)
        {
            return;
        }

        await _ticketPrintWorkflow.PrintOrPreviewCashCutAsync(_detail);
    }

    [RelayCommand]
    public void Close()
    {
        if (IsSubmitting)
        {
            return;
        }

        IsSettledSalesOpen = false;
        SaleDetailModal.CloseDetail();
        PurchaseDetailModal.CloseDetail();
        IsOpen = false;
        ErrorMessage = null;
    }

    private void PopulateFromDetail(CashRegisterCutDetailDto detail)
    {
        _detail = detail;
        IsOpenShift = detail.Status == CashRegisterShiftStatus.Open;
        FolioDisplay = detail.FolioDisplay;
        StatusText = detail.Status == CashRegisterShiftStatus.Open ? "Abierto" : "Cerrado";
        UserDisplay = string.IsNullOrWhiteSpace(detail.UserName) ? "—" : detail.UserName;
        OpenedAtDisplay = detail.OpenedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        ClosedAtDisplay = detail.ClosedAtUtc.HasValue
            ? detail.ClosedAtUtc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : "En curso";
        ClosingNotesDisplay = detail.ClosingNotes ?? string.Empty;
        HasClosingNotes = !string.IsNullOrWhiteSpace(detail.ClosingNotes);
        ErrorMessage = null;

        SummaryRows.Clear();
        SummaryRows.Add(BuildRow("Fondo inicial", detail.OpeningFund, isPositive: true));
        SummaryRows.Add(BuildRow("Depósitos en efectivo", detail.Deposits, isPositive: true));
        SummaryRows.Add(BuildRow(
            "Ventas liquidadas",
            detail.SettledSales,
            isPositive: true,
            actionLabel: detail.SettledSalesList.Count > 0 ? $"Ver ({detail.SettledSalesList.Count})" : null,
            actionCommand: detail.SettledSalesList.Count > 0 ? OpenSettledSalesCommand : null));
        SummaryRows.Add(BuildRow("Cancelaciones y devoluciones", detail.RefundsAndCancellations, isNegative: true));
        SummaryRows.Add(BuildRow("Retiros parciales", detail.PartialWithdrawals, isNegative: true));
        SummaryRows.Add(BuildRow("Total esperado", detail.ExpectedTotal, isSummary: true));

        if (detail.CountedTotal is not null && detail.DifferenceTotal is not null)
        {
            SummaryRows.Add(BuildRow("Contado por usuario", detail.CountedTotal, isSummary: true));
            SummaryRows.Add(BuildRow("Diferencia", detail.DifferenceTotal, isDifference: true));
        }

        DepositsList.Clear();
        foreach (var item in detail.DepositsList)
        {
            DepositsList.Add(new CashRegisterMovementRowViewModel(item));
        }

        RefundsList.Clear();
        foreach (var item in detail.RefundsList)
        {
            RefundsList.Add(new CashRegisterMovementRowViewModel(item));
        }

        WithdrawalsList.Clear();
        Func<Guid, Task>? purchaseDetailOpener = _getPurchaseDetail is not null
            ? purchaseId => PurchaseDetailModal.OpenAsync(purchaseId)
            : null;
        foreach (var item in detail.WithdrawalsList)
        {
            WithdrawalsList.Add(new CashRegisterMovementRowViewModel(item, purchaseDetailOpener));
        }

        _allSettledSales.Clear();
        foreach (var sale in detail.SettledSalesList)
        {
            _allSettledSales.Add(new CashRegisterSettledSaleRowViewModel(
                sale,
                saleId => SaleDetailModal.OpenAsync(saleId)));
        }

        ApplySettledSalesFilter();
        OnPropertyChanged(nameof(HasDeposits));
        OnPropertyChanged(nameof(HasRefunds));
        OnPropertyChanged(nameof(HasWithdrawals));
        OnPropertyChanged(nameof(SettledSalesModalTitle));
    }

    private void ApplySettledSalesFilter()
    {
        var query = (SettledSalesSearchText ?? string.Empty).Trim();
        var compareInfo = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions compareOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        FilteredSettledSales.Clear();
        foreach (var row in _allSettledSales)
        {
            if (string.IsNullOrEmpty(query)
                || compareInfo.IndexOf(row.FolioDisplay, query, compareOptions) >= 0
                || compareInfo.IndexOf(row.Dto.Folio.ToString(CultureInfo.InvariantCulture), query, compareOptions) >= 0
                || compareInfo.IndexOf(row.CustomerDisplay, query, compareOptions) >= 0)
            {
                FilteredSettledSales.Add(row);
            }
        }

        OnPropertyChanged(nameof(TotalSettledSalesCount));
        OnPropertyChanged(nameof(VisibleSettledSalesCount));
        OnPropertyChanged(nameof(HasFilteredSettledSales));
        OnPropertyChanged(nameof(IsFilteredSettledSalesEmpty));
        OnPropertyChanged(nameof(SettledSalesFooterSummary));
    }

    private async Task RefreshCurrentShiftDetailAsync()
    {
        if (_detail is not null && _getCutDetail is not null)
        {
            var refreshed = await _getCutDetail.HandleAsync(_detail.ShiftId);
            if (refreshed is not null)
            {
                PopulateFromDetail(refreshed);
                RecalculateLiveDifferences();
            }
        }

        if (_onShiftDataChangedAsync is not null)
        {
            await _onShiftDataChangedAsync();
        }
    }

    [RelayCommand]
    private async Task ConfirmCloseShiftAsync()
    {
        if (_detail is null || !IsOpenShift || IsSubmitting)
        {
            return;
        }

        ErrorMessage = null;
        if (!TryParseNonNegative(CountedCashInputText, out var countedCash) ||
            !TryParseNonNegative(CountedCardInputText, out var countedCard) ||
            !TryParseNonNegative(CountedTransferInputText, out var countedTransfer))
        {
            ErrorMessage = "Verifica que los montos contados sean números válidos mayores o iguales a cero.";
            return;
        }

        IsSubmitting = true;
        try
        {
            var result = await _closeCashRegister.HandleAsync(new CloseCashRegisterRequest(
                ShiftId: _detail.ShiftId,
                CountedCash: countedCash,
                CountedCard: countedCard,
                CountedTransfer: countedTransfer,
                ClosingNotes: ClosingNotesInput));

            if (result.IsFailure)
            {
                ErrorMessage = result.Error.Message;
                return;
            }

            var shouldPrint = PrintCutOnClose;
            IsOpen = false;
            _toast.ShowSuccess($"Corte {result.Value.FolioDisplay} cerrado correctamente.");
            if (_onClosedAsync is not null)
            {
                await _onClosedAsync(result.Value);
            }

            if (shouldPrint && _ticketPrintWorkflow is not null)
            {
                await _ticketPrintWorkflow.PrintOrPreviewCashCutAsync(result.Value);
            }
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    private void RecalculateLiveDifferences()
    {
        if (_detail is null)
        {
            return;
        }

        var cash = TryParseNonNegative(CountedCashInputText, out var c) ? c : 0m;
        var card = TryParseNonNegative(CountedCardInputText, out var k) ? k : 0m;
        var transfer = TryParseNonNegative(CountedTransferInputText, out var t) ? t : 0m;

        var totalCounted = Math.Round(cash + card + transfer, 2, MidpointRounding.AwayFromZero);
        var diffCash = Math.Round(cash - _detail.ExpectedTotal.Cash, 2, MidpointRounding.AwayFromZero);
        var diffCard = Math.Round(card - _detail.ExpectedTotal.Card, 2, MidpointRounding.AwayFromZero);
        var diffTransfer = Math.Round(transfer - _detail.ExpectedTotal.Transfer, 2, MidpointRounding.AwayFromZero);
        var diffTotal = Math.Round(totalCounted - _detail.ExpectedTotal.Total, 2, MidpointRounding.AwayFromZero);

        CountedTotalText = CurrencyFormatting.FormatSignedCurrency(totalCounted);
        LiveDifferenceCashText = CurrencyFormatting.FormatSignedCurrency(diffCash);
        LiveDifferenceCardText = CurrencyFormatting.FormatSignedCurrency(diffCard);
        LiveDifferenceTransferText = CurrencyFormatting.FormatSignedCurrency(diffTransfer);
        LiveDifferenceTotalText = CurrencyFormatting.FormatSignedCurrency(diffTotal);
        IsLiveDifferenceNegative = diffTotal < 0m;
        IsLiveDifferenceBalanced = diffTotal == 0m;
    }

    private static CashRegisterReconciliationRow BuildRow(
        string label,
        CashRegisterChannelTotals totals,
        bool isPositive = false,
        bool isNegative = false,
        bool isSummary = false,
        bool isDifference = false,
        string? actionLabel = null,
        IRelayCommand? actionCommand = null)
        => new(
            Label: label,
            CashText: CurrencyFormatting.FormatSignedCurrency(totals.Cash),
            CardText: CurrencyFormatting.FormatSignedCurrency(totals.Card),
            TransferText: CurrencyFormatting.FormatSignedCurrency(totals.Transfer),
            TotalText: CurrencyFormatting.FormatSignedCurrency(totals.Total),
            IsPositive: isPositive,
            IsNegative: isNegative,
            IsSummary: isSummary,
            IsDifference: isDifference,
            IsDifferenceNegative: isDifference && totals.Total < 0m,
            ActionLabel: actionLabel,
            ActionCommand: actionCommand);

    private static bool TryParseNonNegative(string? text, out decimal value)
    {
        var normalized = (text ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            value = 0m;
            return true;
        }

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m;
    }
}
