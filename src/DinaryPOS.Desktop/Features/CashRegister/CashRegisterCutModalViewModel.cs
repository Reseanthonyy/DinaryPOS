using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;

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
    bool IsDifferenceNegative = false);

public sealed class CashRegisterMovementRowViewModel
{
    public CashRegisterMovementRowViewModel(CashRegisterMovementDto dto)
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
    }

    public CashRegisterMovementDto Dto { get; }

    public string TimeText { get; }

    public string Concept => Dto.Concept;

    public string? Notes => Dto.Notes;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string TagDisplay { get; }

    public string UserDisplay { get; }

    public string AmountText { get; }
}

public sealed partial class CashRegisterCutModalViewModel : ObservableObject
{
    private readonly CloseCashRegisterHandler _closeCashRegister;
    private readonly IToastService _toast;
    private readonly Func<CashRegisterCutDetailDto, Task>? _onClosedAsync;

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

    public CashRegisterCutModalViewModel(
        CloseCashRegisterHandler closeCashRegister,
        IToastService toast,
        Func<CashRegisterCutDetailDto, Task>? onClosedAsync = null)
    {
        _closeCashRegister = closeCashRegister;
        _toast = toast;
        _onClosedAsync = onClosedAsync;
    }

    public ObservableCollection<CashRegisterReconciliationRow> SummaryRows { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> DepositsList { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> RefundsList { get; } = [];

    public ObservableCollection<CashRegisterMovementRowViewModel> WithdrawalsList { get; } = [];

    public bool HasDeposits => DepositsList.Count > 0;

    public bool HasRefunds => RefundsList.Count > 0;

    public bool HasWithdrawals => WithdrawalsList.Count > 0;

    public bool IsReadOnlyView => !IsClosingMode;

    public bool CanSwitchToClose => IsOpenShift && !IsClosingMode;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string ModalTitle => IsClosingMode
        ? $"Corte de caja {FolioDisplay}"
        : $"Detalle de corte {FolioDisplay}";

    public void OpenDetail(CashRegisterCutDetailDto detail, bool startInClosingMode)
    {
        _detail = detail;
        IsOpenShift = detail.Status == CashRegisterShiftStatus.Open;
        IsClosingMode = IsOpenShift && startInClosingMode;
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
        SummaryRows.Add(BuildRow("Ventas liquidadas", detail.SettledSales, isPositive: true));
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
        foreach (var item in detail.WithdrawalsList)
        {
            WithdrawalsList.Add(new CashRegisterMovementRowViewModel(item));
        }

        CountedCashInputText = detail.ExpectedTotal.Cash.ToString("0.00", CultureInfo.InvariantCulture);
        CountedCardInputText = detail.ExpectedTotal.Card.ToString("0.00", CultureInfo.InvariantCulture);
        CountedTransferInputText = detail.ExpectedTotal.Transfer.ToString("0.00", CultureInfo.InvariantCulture);
        ClosingNotesInput = string.Empty;
        RecalculateLiveDifferences();

        OnPropertyChanged(nameof(HasDeposits));
        OnPropertyChanged(nameof(HasRefunds));
        OnPropertyChanged(nameof(HasWithdrawals));
        OnPropertyChanged(nameof(ModalTitle));
        IsOpen = true;
    }

    partial void OnCountedCashInputTextChanged(string value) => RecalculateLiveDifferences();

    partial void OnCountedCardInputTextChanged(string value) => RecalculateLiveDifferences();

    partial void OnCountedTransferInputTextChanged(string value) => RecalculateLiveDifferences();

    [RelayCommand]
    private void SwitchToCloseMode()
    {
        if (IsOpenShift)
        {
            ErrorMessage = null;
            IsClosingMode = true;
            RecalculateLiveDifferences();
        }
    }

    [RelayCommand]
    public void Close()
    {
        if (IsSubmitting)
        {
            return;
        }

        IsOpen = false;
        ErrorMessage = null;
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

            IsOpen = false;
            _toast.ShowSuccess($"Corte {result.Value.FolioDisplay} cerrado correctamente.");
            if (_onClosedAsync is not null)
            {
                await _onClosedAsync(result.Value);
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
        bool isDifference = false)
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
            IsDifferenceNegative: isDifference && totals.Total < 0m);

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
