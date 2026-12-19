using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.DepositCash;
using DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;
using DinaryPOS.Application.Features.CashRegister.OpenCashRegister;
using DinaryPOS.Application.Features.CashRegister.WithdrawCash;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.GetQuotationForPos;
using DinaryPOS.Application.Features.Quotations.SaveQuotation;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;

namespace DinaryPOS.Desktop.Features.Pos;

public sealed record PosExpenseCategoryOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class PosViewModel : PageViewModelBase
{
    private static readonly PosExpenseCategoryOption NoExpenseCategoryOption = new(null, "Sin categoría");

    private readonly PosSessionState _session;
    private readonly GetPosCatalogHandler _getCatalog;
    private readonly CompleteSaleHandler _completeSale;
    private readonly PosCustomersHandler _customersHandler;
    private readonly GetActiveCashRegisterHandler _getActiveCashRegister;
    private readonly OpenCashRegisterHandler _openCashRegister;
    private readonly DepositCashHandler _depositCash;
    private readonly WithdrawCashHandler _withdrawCash;
    private readonly GetCashRegisterCutDetailHandler _getCutDetail;
    private readonly GetUnpaidPurchasesForCashHandler _getUnpaidPurchases;
    private readonly GetExpenseCategoriesHandler _getExpenseCategories;
    private readonly IToastService _toast;
    private readonly ITicketPrintWorkflowService? _ticketPrintWorkflow;
    private readonly SaveQuotationHandler? _saveQuotation;
    private readonly GetQuotationForPosHandler? _getQuotationForPos;

    private bool _suppressNextOpenShiftPrompt;
    private int _quotationCustomerSearchVersion;
    private CancellationTokenSource? _quotationCustomerSearchCts;

    private Guid? _selectedGroupId;
    private bool _suppressSearchReload;
    private int _catalogLoadVersion;
    private int _searchVersion;
    private int _customerSearchVersion;
    private CancellationTokenSource? _catalogLoadCts;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _customerSearchCts;
    private PosProductDto? _bulkTargetProduct;
    private PosCartLine? _bulkEditingLine;
    private PosCartLine? _priceEditingLine;
    private int _highlightedSearchIndex = -1;
    private bool _hasUserMovedSearchSelection;
    private int _notFoundNoticeVersion;

    [ObservableProperty]
    private PosTicketTab? _activeTicket;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualSearchMode))]
    [NotifyPropertyChangedFor(nameof(SearchModeIconData))]
    [NotifyPropertyChangedFor(nameof(SearchPlaceholderText))]
    [NotifyPropertyChangedFor(nameof(SearchModeToolTip))]
    private bool _isBarcodeScannerMode;

    [ObservableProperty]
    private bool _isSearchDropdownOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchNotFoundNotice))]
    private string? _searchNotFoundMessage;

    [ObservableProperty]
    private bool _isSearchEmptyResult;

    [ObservableProperty]
    private string _searchEmptyResultMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoadingCatalog;

    [ObservableProperty]
    private bool _isProcessingSale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFeedback))]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackError;

    // 1. Bulk quantity / amount calculator modal ("Calcular cantidad por precio")
    [ObservableProperty]
    private bool _isBulkModalOpen;

    [ObservableProperty]
    private string _bulkProductName = string.Empty;

    [ObservableProperty]
    private string _bulkUnitPriceText = string.Empty;

    [ObservableProperty]
    private string _bulkUnitSymbol = "kg";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBulkByQuantityMode))]
    [NotifyPropertyChangedFor(nameof(BulkInputLabel))]
    [NotifyPropertyChangedFor(nameof(BulkInputPlaceholder))]
    private bool _isBulkByAmountMode = true;

    [ObservableProperty]
    private string _bulkInputText = string.Empty;

    [ObservableProperty]
    private string _bulkPreviewText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBulkError))]
    private string? _bulkError;

    // 2. Line Price / Discount % edit modal (pencil icon on P. Unit)
    [ObservableProperty]
    private bool _isLinePriceModalOpen;

    [ObservableProperty]
    private string _linePriceProductName = string.Empty;

    [ObservableProperty]
    private string _linePriceOriginalText = string.Empty;

    [ObservableProperty]
    private string _lineNewUnitPriceText = string.Empty;

    [ObservableProperty]
    private string _lineDiscountPercentText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLinePriceError))]
    private string? _linePriceError;

    // 3. Ticket Notes modal ("Comentarios en ticket")
    [ObservableProperty]
    private bool _isNotesModalOpen;

    [ObservableProperty]
    private string _ticketNotesInput = string.Empty;

    // 4. Customers modal ("Clientes")
    [ObservableProperty]
    private bool _isAssignModalOpen;

    [ObservableProperty]
    private string _customerSearchText = string.Empty;

    [ObservableProperty]
    private string _newCustomerName = string.Empty;

    [ObservableProperty]
    private string _newCustomerPhone = string.Empty;

    [ObservableProperty]
    private string _newCustomerEmail = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomerError))]
    private string? _customerError;

    // 6. Payment modal ("Pago")
    [ObservableProperty]
    private bool _isPaymentModalOpen;

    [ObservableProperty]
    private string _cashInputText = string.Empty;

    [ObservableProperty]
    private string _cardInputText = string.Empty;

    [ObservableProperty]
    private string _transferInputText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaymentError))]
    private string? _paymentError;

    [ObservableProperty]
    private string _paymentChangeText = "$0.00";

    [ObservableProperty]
    private bool _isPaymentSufficient = true;

    [ObservableProperty]
    private string _paymentRemainingText = string.Empty;

    // 7. Cash Register (Active shift, Open, Deposit, Withdraw, Cut modal)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveShift))]
    [NotifyPropertyChangedFor(nameof(HasNoActiveShift))]
    [NotifyPropertyChangedFor(nameof(ActiveShiftPillText))]
    [NotifyPropertyChangedFor(nameof(WithdrawAvailableCashText))]
    private ActiveCashRegisterDto? _activeShift;

    [ObservableProperty]
    private bool _isCashBusy;

    [ObservableProperty]
    private bool _isOpenShiftModalOpen;

    [ObservableProperty]
    private string _openingFundInputText = "0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenShiftError))]
    private string? _openShiftError;

    [ObservableProperty]
    private bool _isDepositModalOpen;

    [ObservableProperty]
    private string _depositAmountText = string.Empty;

    [ObservableProperty]
    private string _depositConceptText = string.Empty;

    [ObservableProperty]
    private string _depositNotesText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDepositError))]
    private string? _depositError;

    [ObservableProperty]
    private bool _isWithdrawModalOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWithdrawPurchaseMode))]
    [NotifyPropertyChangedFor(nameof(IsWithdrawExpenseMode))]
    [NotifyPropertyChangedFor(nameof(IsWithdrawGeneralMode))]
    [NotifyPropertyChangedFor(nameof(IsWithdrawAmountEditable))]
    [NotifyPropertyChangedFor(nameof(ShowWithdrawConceptField))]
    private CashWithdrawalReason _withdrawReason = CashWithdrawalReason.PurchasePayment;

    [ObservableProperty]
    private UnpaidPurchaseOptionDto? _selectedUnpaidPurchase;

    [ObservableProperty]
    private PosExpenseCategoryOption? _selectedWithdrawExpenseCategory = NoExpenseCategoryOption;

    [ObservableProperty]
    private string _withdrawConceptText = string.Empty;

    [ObservableProperty]
    private string _withdrawAmountText = string.Empty;

    [ObservableProperty]
    private string _withdrawNotesText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWithdrawError))]
    private string? _withdrawError;

    // 8. Ticket printing toggles
    [ObservableProperty]
    private bool _printTicketOnSale;

    [ObservableProperty]
    private bool _printDepositReceipt;

    [ObservableProperty]
    private bool _printWithdrawReceipt;

    // 9. Quick Save Quotation modal ("Guardar cotización")
    [ObservableProperty]
    private bool _isQuotationModalOpen;

    [ObservableProperty]
    private bool _isSavingQuotation;

    [ObservableProperty]
    private string _quotationNotesInput = string.Empty;

    [ObservableProperty]
    private string _quotationCustomerSearchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuotationCustomer))]
    [NotifyPropertyChangedFor(nameof(QuotationCustomerDisplay))]
    private CustomerLookupDto? _selectedQuotationCustomer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuotationError))]
    private string? _quotationError;

    public PosViewModel(
        PosSessionState session,
        GetPosCatalogHandler getCatalog,
        CompleteSaleHandler completeSale,
        PosCustomersHandler customersHandler,
        GetActiveCashRegisterHandler getActiveCashRegister,
        OpenCashRegisterHandler openCashRegister,
        DepositCashHandler depositCash,
        WithdrawCashHandler withdrawCash,
        CloseCashRegisterHandler closeCashRegister,
        GetCashRegisterCutDetailHandler getCutDetail,
        GetUnpaidPurchasesForCashHandler getUnpaidPurchases,
        GetExpenseCategoriesHandler getExpenseCategories,
        IToastService toast,
        GetSaleDetailHandler? getSaleDetail = null,
        CancelSaleHandler? cancelSale = null,
        ReturnSaleItemHandler? returnSaleItem = null,
        GetPurchaseDetailHandler? getPurchaseDetail = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null,
        SaveQuotationHandler? saveQuotation = null,
        GetQuotationForPosHandler? getQuotationForPos = null)
    {
        _session = session;
        _getCatalog = getCatalog;
        _completeSale = completeSale;
        _customersHandler = customersHandler;
        _getActiveCashRegister = getActiveCashRegister;
        _openCashRegister = openCashRegister;
        _depositCash = depositCash;
        _withdrawCash = withdrawCash;
        _getCutDetail = getCutDetail;
        _getUnpaidPurchases = getUnpaidPurchases;
        _getExpenseCategories = getExpenseCategories;
        _toast = toast;
        _ticketPrintWorkflow = ticketPrintWorkflow;
        _saveQuotation = saveQuotation;
        _getQuotationForPos = getQuotationForPos;

        CutModal = new CashRegisterCutModalViewModel(
            closeCashRegister,
            toast,
            onClosedAsync: async _ =>
            {
                ActiveShift = null;
                await RefreshActiveShiftAsync();
            },
            getCutDetail: getCutDetail,
            getSaleDetail: getSaleDetail,
            cancelSale: cancelSale,
            returnSaleItem: returnSaleItem,
            getPurchaseDetail: getPurchaseDetail,
            onShiftDataChangedAsync: RefreshActiveShiftAsync,
            ticketPrintWorkflow: ticketPrintWorkflow);

        EnsureAtLeastOneTicket();
        SelectTicket(_session.ActiveTicket ?? _session.Tickets[0]);
    }

    public CashRegisterCutModalViewModel CutModal { get; }

    public ObservableCollection<UnpaidPurchaseOptionDto> UnpaidPurchases { get; } = [];

    public ObservableCollection<PosExpenseCategoryOption> WithdrawExpenseCategories { get; } = [NoExpenseCategoryOption];

    public bool HasActiveShift => ActiveShift is not null;

    public bool HasNoActiveShift => ActiveShift is null;

    public string ActiveShiftPillText => ActiveShift is null
        ? "Sin caja abierta"
        : $"Caja {ActiveShift.FolioDisplay}";

    public string WithdrawAvailableCashText => ActiveShift is null
        ? "$0.00"
        : $"${ActiveShift.CurrentAvailableCash.ToString("N2", CultureInfo.InvariantCulture)}";

    public bool HasOpenShiftError => !string.IsNullOrWhiteSpace(OpenShiftError);

    public bool HasDepositError => !string.IsNullOrWhiteSpace(DepositError);

    public bool HasWithdrawError => !string.IsNullOrWhiteSpace(WithdrawError);

    public bool IsWithdrawPurchaseMode => WithdrawReason == CashWithdrawalReason.PurchasePayment;

    public bool IsWithdrawExpenseMode => WithdrawReason == CashWithdrawalReason.OperatingExpense;

    public bool IsWithdrawGeneralMode => WithdrawReason == CashWithdrawalReason.GeneralWithdrawal;

    public bool IsWithdrawAmountEditable => !IsWithdrawPurchaseMode;

    public bool ShowWithdrawConceptField => !IsWithdrawPurchaseMode;

    public bool HasUnpaidPurchases => UnpaidPurchases.Count > 0;

    public bool HasNoUnpaidPurchases => UnpaidPurchases.Count == 0;

    public override string ModuleKey => "pos";

    public override string Title => "Punto de Venta";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Pos;

    public override string StatusLabel => "Activo";

    public ObservableCollection<PosTicketTab> Tickets => _session.Tickets;

    public ObservableCollection<PosGroupFilterChip> GroupChips { get; } = [];

    public ObservableCollection<PosProductCardViewModel> GroupProducts { get; } = [];

    public ObservableCollection<PosProductCardViewModel> SearchResults { get; } = [];

    public ObservableCollection<PosCustomerOptionViewModel> CustomerOptions { get; } = [];

    public ObservableCollection<PosCustomerOptionViewModel> QuotationCustomerOptions { get; } = [];

    public bool HasQuotationCustomer => SelectedQuotationCustomer is not null;

    public string QuotationCustomerDisplay => SelectedQuotationCustomer?.Name ?? "Público en general";

    public bool HasQuotationCustomerOptions => QuotationCustomerOptions.Count > 0;

    public bool HasQuotationCustomerSearchText => !string.IsNullOrWhiteSpace(QuotationCustomerSearchText);

    public bool ShowNoQuotationCustomerMatches => HasQuotationCustomerSearchText && !HasQuotationCustomerOptions;

    public bool HasQuotationError => !string.IsNullOrWhiteSpace(QuotationError);

    public string QuotationModalTitle => ActiveTicket?.IsEditingQuotation == true
        ? $"Guardar cambios · {ActiveTicket.QuotationFolioDisplay}"
        : "Guardar cotización";

    public string QuotationSummaryText => ActiveTicket is null
        ? string.Empty
        : $"{ActiveTicket.ItemsCountText} · Total: {ActiveTicket.TotalText}";

    public bool CanSaveQuotations => _saveQuotation is not null;

    public bool HasGroupProducts => GroupProducts.Count > 0;

    public bool IsGroupProductsEmpty => !IsLoadingCatalog && GroupProducts.Count == 0;

    public bool HasSearchResults => SearchResults.Count > 0;

    public bool HasCustomerOptions => CustomerOptions.Count > 0;

    public bool HasCustomerSearchText => !string.IsNullOrWhiteSpace(CustomerSearchText);

    public bool ShowNoCustomerMatches => HasCustomerSearchText && !HasCustomerOptions;

    public bool HasAssignedCustomer => ActiveTicket?.HasCustomer == true;

    public string AssignedCustomerDisplay => ActiveTicket?.CustomerDisplay ?? "Público en general";

    public bool HasFeedback => !string.IsNullOrWhiteSpace(FeedbackMessage);

    public bool HasBulkError => !string.IsNullOrWhiteSpace(BulkError);

    public bool IsBulkByQuantityMode => !IsBulkByAmountMode;

    public string BulkInputLabel => IsBulkByAmountMode
        ? "Importe a cobrar ($)"
        : $"Cantidad ({BulkUnitSymbol})";

    public string BulkInputPlaceholder => IsBulkByAmountMode ? "Ej. 40" : "Ej. 0.5";

    public bool HasLinePriceError => !string.IsNullOrWhiteSpace(LinePriceError);

    public bool HasCustomerError => !string.IsNullOrWhiteSpace(CustomerError);

    public bool HasPaymentError => !string.IsNullOrWhiteSpace(PaymentError);

    public string PaymentTotalText => ActiveTicket?.TotalText ?? "$0.00";

    public bool IsManualSearchMode => !IsBarcodeScannerMode;

    public string SearchModeIconData => IsBarcodeScannerMode ? AppIcons.Barcode : AppIcons.Search;

    public string SearchPlaceholderText => IsBarcodeScannerMode
        ? "Listo para escanear..."
        : "Buscar producto o código (F2)...";

    public string SearchModeToolTip => IsBarcodeScannerMode
        ? "Modo escáner activo: lectura automática sin escritura manual (clic para volver a búsqueda manual)"
        : "Modo búsqueda manual (clic para cambiar a escáner de código de barras)";

    public int HighlightedSearchIndex => _highlightedSearchIndex;

    public bool CanAdjustLastAddedLine => ActiveTicket?.HasLastAddedLine == true;

    public bool HasSearchNotFoundNotice => !string.IsNullOrWhiteSpace(SearchNotFoundMessage);

    public event EventHandler? FocusSearchRequested;

    public event EventHandler? ClearSearchFocusRequested;

    public event EventHandler<int>? HighlightedSearchIndexChanged;

    public override void OnNavigatedTo()
    {
        IsBarcodeScannerMode = false;
        ClearSearchNotFoundNotice();
        ClearSearchSilent();
        _ = EnsureActiveShiftOnEntryAsync();
        _ = LoadGroupCatalogAsync();
        RequestSearchFocusIfManual();
    }

    partial void OnSelectedUnpaidPurchaseChanged(UnpaidPurchaseOptionDto? value)
    {
        if (IsWithdrawPurchaseMode)
        {
            WithdrawAmountText = value is not null
                ? value.Total.ToString("0.00", CultureInfo.InvariantCulture)
                : string.Empty;
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressSearchReload && IsManualSearchMode)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                ClearSearchNotFoundNotice();
            }

            _ = DebouncedSearchDropdownAsync(value);
        }
    }

    partial void OnCustomerSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasCustomerSearchText));
        OnPropertyChanged(nameof(ShowNoCustomerMatches));

        if (!IsAssignModalOpen)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            ClearCustomerOptions();
            return;
        }

        _ = DebouncedLoadCustomerOptionsAsync();
    }

    partial void OnIsLoadingCatalogChanged(bool value) => OnPropertyChanged(nameof(IsGroupProductsEmpty));

    partial void OnBulkInputTextChanged(string value) => UpdateBulkPreview();

    partial void OnIsBulkByAmountModeChanged(bool value) => UpdateBulkPreview();

    partial void OnCashInputTextChanged(string value) => RecalculatePaymentSummary();

    partial void OnCardInputTextChanged(string value) => RecalculatePaymentSummary();

    partial void OnTransferInputTextChanged(string value) => RecalculatePaymentSummary();

    partial void OnQuotationCustomerSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasQuotationCustomerSearchText));
        OnPropertyChanged(nameof(ShowNoQuotationCustomerMatches));

        if (!IsQuotationModalOpen)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            ClearQuotationCustomerOptions();
            return;
        }

        _ = DebouncedLoadQuotationCustomerOptionsAsync();
    }

    [RelayCommand]
    private void OpenQuotationModal()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty)
        {
            return;
        }

        if (_saveQuotation is null)
        {
            SetFeedback("El módulo de cotizaciones no está disponible.", isError: true);
            return;
        }

        SelectedQuotationCustomer = ActiveTicket.AssignedCustomer;
        QuotationNotesInput = ActiveTicket.Notes ?? string.Empty;
        QuotationCustomerSearchText = string.Empty;
        QuotationError = null;
        ClearQuotationCustomerOptions();
        OnPropertyChanged(nameof(QuotationModalTitle));
        OnPropertyChanged(nameof(QuotationSummaryText));
        IsQuotationModalOpen = true;
    }

    [RelayCommand]
    private void CancelQuotationModal()
    {
        if (IsSavingQuotation)
        {
            return;
        }

        IsQuotationModalOpen = false;
        QuotationError = null;
        ClearQuotationCustomerOptions();
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ClearQuotationCustomer()
    {
        SelectedQuotationCustomer = null;
        QuotationCustomerSearchText = string.Empty;
        ClearQuotationCustomerOptions();
    }

    [RelayCommand]
    private void UnlinkQuotation()
    {
        if (ActiveTicket is null || !ActiveTicket.IsEditingQuotation)
        {
            return;
        }

        var folio = ActiveTicket.QuotationFolioDisplay;
        ActiveTicket.ClearQuotationLink();
        SetFeedback($"Se salió de la edición de la cotización {folio}.", isError: false);
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private async Task ConfirmSaveQuotationAsync()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty || _saveQuotation is null || IsSavingQuotation)
        {
            return;
        }

        QuotationError = null;
        IsSavingQuotation = true;
        try
        {
            var items = ActiveTicket.Lines
                .Select(l => new SaveQuotationItemRequest(
                    ProductId: l.ProductId,
                    Quantity: l.Quantity,
                    CustomUnitPrice: l.CustomUnitPrice,
                    DiscountPercent: l.DiscountPercent))
                .ToList();

            var result = await _saveQuotation.HandleAsync(new SaveQuotationRequest(
                Items: items,
                QuotationId: ActiveTicket.QuotationId,
                CustomerId: SelectedQuotationCustomer?.Id,
                Notes: QuotationNotesInput));

            if (result.IsFailure)
            {
                QuotationError = result.Error.Message;
                return;
            }

            var saved = result.Value;
            var shouldPrint = PrintTicketOnSale;
            IsQuotationModalOpen = false;
            ClearQuotationCustomerOptions();

            if (_session.Tickets.Count > 1)
            {
                var finishedTab = ActiveTicket;
                _session.Tickets.Remove(finishedTab);
                SelectTicket(_session.Tickets[0]);
            }
            else
            {
                ActiveTicket.Clear();
                NotifyAssignedCustomerChanged();
            }

            var actionText = saved.IsUpdate ? "actualizada" : "guardada";
            SetFeedback(
                $"Cotización {saved.FolioDisplay} {actionText} · Total: ${saved.Total.ToString("N2", CultureInfo.InvariantCulture)}",
                isError: false);

            if (shouldPrint && _ticketPrintWorkflow is not null)
            {
                await _ticketPrintWorkflow.PrintOrPreviewQuotationAsync(saved.Id);
            }

            RequestSearchFocusIfManual();
        }
        finally
        {
            IsSavingQuotation = false;
        }
    }

    public async Task<bool> LoadQuotationAsync(Guid quotationId, bool openPaymentImmediately = false)
    {
        if (_getQuotationForPos is null)
        {
            SetFeedback("No se pudo cargar la cotización seleccionada.", isError: true);
            return false;
        }

        var existingTab = _session.Tickets.FirstOrDefault(t => t.QuotationId == quotationId);
        if (existingTab is not null)
        {
            SelectTicket(existingTab);
            if (!openPaymentImmediately)
            {
                _suppressNextOpenShiftPrompt = true;
            }
            else
            {
                OpenPaymentModalCommand.Execute(null);
            }

            return true;
        }

        var dto = await _getQuotationForPos.HandleAsync(quotationId);
        if (dto is null)
        {
            SetFeedback("La cotización seleccionada ya no está pendiente o no existe.", isError: true);
            return false;
        }

        if (dto.ActiveLines.Count == 0)
        {
            var deletedList = dto.InactiveProductNames.Count > 0
                ? string.Join(", ", dto.InactiveProductNames)
                : "productos eliminados";
            SetFeedback(
                $"No se pudo abrir {dto.FolioDisplay} porque todos sus productos fueron eliminados ({deletedList}).",
                isError: true);
            return false;
        }

        PosTicketTab targetTab;
        if (ActiveTicket is not null && ActiveTicket.IsEmpty && !ActiveTicket.IsEditingQuotation)
        {
            targetTab = ActiveTicket;
        }
        else
        {
            targetTab = CreateTicketTab();
            _session.Tickets.Add(targetTab);
        }

        targetTab.Clear();
        targetTab.AttachQuotation(dto.Id, dto.FolioDisplay);
        targetTab.AssignedCustomer = dto.Customer;
        targetTab.Notes = dto.Notes;

        foreach (var line in dto.ActiveLines)
        {
            targetTab.LoadQuotationLine(
                line.Product,
                line.Quantity,
                line.CustomUnitPrice,
                line.DiscountPercent);
        }

        SelectTicket(targetTab);

        var hasInactive = dto.InactiveProductNames.Count > 0;
        var priceChanged = targetTab.Total != dto.SavedTotal;

        if (hasInactive && priceChanged)
        {
            SetFeedback(
                $"{dto.FolioDisplay} abierta. Se omitieron eliminados ({string.Join(", ", dto.InactiveProductNames)}) y se actualizaron precios (${dto.SavedTotal:N2} → ${targetTab.Total:N2}).",
                isError: false);
        }
        else if (hasInactive)
        {
            SetFeedback(
                $"{dto.FolioDisplay} abierta. Se omitieron productos eliminados del catálogo: {string.Join(", ", dto.InactiveProductNames)}.",
                isError: false);
        }
        else if (priceChanged)
        {
            SetFeedback(
                $"Precios actualizados al catálogo vigente (${dto.SavedTotal:N2} → ${targetTab.Total:N2}).",
                isError: false);
        }

        if (!openPaymentImmediately)
        {
            _suppressNextOpenShiftPrompt = true;
        }
        else if (!hasInactive && !priceChanged)
        {
            await RefreshActiveShiftAsync();
            if (ActiveShift is null)
            {
                BeginOpenShiftPrompt("Abre una caja registradora antes de cobrar la cotización.");
            }
            else
            {
                OpenPaymentModalCommand.Execute(null);
            }
        }
        else
        {
            // Keep cart visible so cashier reviews price/item changes before confirming payment
            _suppressNextOpenShiftPrompt = true;
        }

        return true;
    }

    private async Task DebouncedLoadQuotationCustomerOptionsAsync()
    {
        var version = ++_quotationCustomerSearchVersion;
        var token = ReplaceCts(ref _quotationCustomerSearchCts);
        try
        {
            await Task.Delay(180, token);
            if (version != _quotationCustomerSearchVersion || !IsQuotationModalOpen || token.IsCancellationRequested)
            {
                return;
            }

            var items = await _customersHandler.SearchAsync(QuotationCustomerSearchText, cancellationToken: token);
            if (version != _quotationCustomerSearchVersion || token.IsCancellationRequested)
            {
                return;
            }

            QuotationCustomerOptions.Clear();
            foreach (var item in items)
            {
                QuotationCustomerOptions.Add(new PosCustomerOptionViewModel(
                    item,
                    isAssigned: SelectedQuotationCustomer?.Id == item.Id,
                    onSelect: SelectQuotationCustomer));
            }

            OnPropertyChanged(nameof(HasQuotationCustomerOptions));
            OnPropertyChanged(nameof(ShowNoQuotationCustomerMatches));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SelectQuotationCustomer(CustomerLookupDto customer)
    {
        SelectedQuotationCustomer = customer;
        QuotationCustomerSearchText = string.Empty;
        ClearQuotationCustomerOptions();
    }

    private void ClearQuotationCustomerOptions()
    {
        _quotationCustomerSearchVersion++;
        CancelAndDisposeCts(ref _quotationCustomerSearchCts);
        QuotationCustomerOptions.Clear();
        OnPropertyChanged(nameof(HasQuotationCustomerOptions));
        OnPropertyChanged(nameof(ShowNoQuotationCustomerMatches));
    }

    [RelayCommand]
    private void NewTicket()
    {
        var tab = CreateTicketTab();
        _session.Tickets.Add(tab);
        SelectTicket(tab);
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ClearActiveTicket()
    {
        ActiveTicket?.Clear();
        NotifyAssignedCustomerChanged();
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ToggleSearchMode()
    {
        IsBarcodeScannerMode = !IsBarcodeScannerMode;
        ClearSearchNotFoundNotice();
        ClearSearchSilent();

        if (IsManualSearchMode)
        {
            RequestSearchFocusIfManual();
        }
        else
        {
            ClearSearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void MoveSearchSelectionDown()
    {
        if (!IsSearchDropdownOpen || SearchResults.Count == 0)
        {
            return;
        }

        var next = _highlightedSearchIndex < 0
            ? 0
            : Math.Min(_highlightedSearchIndex + 1, SearchResults.Count - 1);
        SetHighlightedSearchIndex(next, userInitiated: true);
    }

    [RelayCommand]
    private void MoveSearchSelectionUp()
    {
        if (!IsSearchDropdownOpen || SearchResults.Count == 0)
        {
            return;
        }

        var prev = _highlightedSearchIndex <= 0
            ? 0
            : _highlightedSearchIndex - 1;
        SetHighlightedSearchIndex(prev, userInitiated: true);
    }

    public void HighlightSearchResult(PosProductCardViewModel item)
    {
        var index = SearchResults.IndexOf(item);
        if (index >= 0 && index != _highlightedSearchIndex)
        {
            SetHighlightedSearchIndex(index, userInitiated: true);
        }
    }

    [RelayCommand]
    private void IncrementLastAddedLine() => ActiveTicket?.IncrementLastAddedLine();

    [RelayCommand]
    private void DecrementLastAddedLine() => ActiveTicket?.DecrementLastAddedLine();

    [RelayCommand]
    private void DismissSearchNotFoundNotice() => ClearSearchNotFoundNotice();

    public async Task SubmitScannedBarcodeAsync(string rawBarcode)
    {
        var trimmed = rawBarcode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return;
        }

        var exact = await _getCatalog.FindByBarcodeAsync(trimmed);
        if (exact is not null)
        {
            ClearSearchNotFoundNotice();
            HandleProductTap(exact);
            return;
        }

        ShowSearchNotFoundNotice($"Código no encontrado: {trimmed}");
    }

    [RelayCommand]
    private void DismissFeedback() => _toast.Dismiss();

    [RelayCommand]
    private void CloseSearchDropdown()
    {
        IsSearchDropdownOpen = false;
        IsSearchEmptyResult = false;
        SearchEmptyResultMessage = string.Empty;
        _hasUserMovedSearchSelection = false;
        SetHighlightedSearchIndex(-1, userInitiated: false);
    }

    [RelayCommand]
    private async Task SubmitSearchAsync()
    {
        if (IsBarcodeScannerMode)
        {
            return;
        }

        var text = SearchText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (IsSearchDropdownOpen &&
            SearchResults.Count > 0 &&
            _highlightedSearchIndex >= 0 &&
            _highlightedSearchIndex < SearchResults.Count)
        {
            if (_hasUserMovedSearchSelection)
            {
                var chosen = SearchResults[_highlightedSearchIndex].Product;
                ClearSearchSilent();
                HandleProductTap(chosen);
                return;
            }

            var exactMatch = await _getCatalog.FindByBarcodeAsync(text);
            var selected = exactMatch ?? SearchResults[_highlightedSearchIndex].Product;
            ClearSearchSilent();
            HandleProductTap(selected);
            return;
        }

        // 1. Exact barcode match (hardware scanner flow)
        var exact = await _getCatalog.FindByBarcodeAsync(text);
        if (exact is not null)
        {
            ClearSearchSilent();
            HandleProductTap(exact);
            return;
        }

        // 2. If search dropdown has matches, pick the first match on Enter (or query directly if Enter beat debounce)
        if (SearchResults.Count > 0)
        {
            var first = SearchResults[0].Product;
            ClearSearchSilent();
            HandleProductTap(first);
            return;
        }

        var directMatches = await _getCatalog.SearchAsync(text, limit: 1);
        if (directMatches.Count > 0)
        {
            ClearSearchSilent();
            HandleProductTap(directMatches[0]);
            return;
        }

        ClearSearchSilent();
        ShowSearchNotFoundNotice($"Sin resultados para \"{text}\"");
        RequestSearchFocusIfManual();
    }

    // --- Bulk Calculator Modal ---

    [RelayCommand]
    private void SetBulkMode(string mode)
    {
        IsBulkByAmountMode = !string.Equals(mode, "qty", StringComparison.OrdinalIgnoreCase);
        BulkError = null;
        UpdateBulkPreview();
    }

    [RelayCommand]
    private void CancelBulkModal()
    {
        IsBulkModalOpen = false;
        _bulkTargetProduct = null;
        _bulkEditingLine = null;
        BulkError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ConfirmBulkModal()
    {
        if (_bulkTargetProduct is null || ActiveTicket is null)
        {
            return;
        }

        BulkError = null;
        if (!TryParsePositiveDecimal(BulkInputText, out var parsed))
        {
            BulkError = IsBulkByAmountMode
                ? "Ingresa un importe mayor a cero (ej. 40)."
                : $"Ingresa una cantidad en {BulkUnitSymbol} mayor a cero (ej. 0.5).";
            return;
        }

        decimal quantity;
        if (IsBulkByAmountMode)
        {
            if (_bulkTargetProduct.SalePrice <= 0m)
            {
                BulkError = "Este producto tiene precio $0.00; captura la cantidad directamente.";
                return;
            }

            quantity = Math.Round(parsed / _bulkTargetProduct.SalePrice, 4, MidpointRounding.AwayFromZero);
            if (quantity <= 0m)
            {
                BulkError = "El importe es demasiado pequeño para calcular la cantidad.";
                return;
            }
        }
        else
        {
            quantity = Math.Round(parsed, 4, MidpointRounding.AwayFromZero);
        }

        if (_bulkEditingLine is not null)
        {
            _bulkEditingLine.SetQuantity(quantity);
            ActiveTicket.NotifyTotalsChanged();
        }
        else
        {
            ActiveTicket.AddOrIncrement(_bulkTargetProduct, quantity);
        }

        IsBulkModalOpen = false;
        _bulkTargetProduct = null;
        _bulkEditingLine = null;
        RequestSearchFocusIfManual();
    }

    // --- Line Price / Discount % Modal (Pencil Icon) ---

    private void OpenLinePriceModal(PosCartLine line)
    {
        _priceEditingLine = line;
        LinePriceProductName = line.Name;
        LinePriceOriginalText = $"Precio catálogo: ${line.Product.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";
        LineNewUnitPriceText = line.EffectiveUnitPrice.ToString("0.00", CultureInfo.InvariantCulture);
        LineDiscountPercentText = line.DiscountPercent.HasValue
            ? line.DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)
            : string.Empty;
        LinePriceError = null;
        IsLinePriceModalOpen = true;
    }

    [RelayCommand]
    private void CancelLinePriceModal()
    {
        IsLinePriceModalOpen = false;
        _priceEditingLine = null;
        LinePriceError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ConfirmLinePriceModal()
    {
        if (_priceEditingLine is null || ActiveTicket is null)
        {
            return;
        }

        LinePriceError = null;
        if (!TryParseNonNegativeDecimal(LineNewUnitPriceText, out var newUnitPrice))
        {
            LinePriceError = "Ingresa un precio unitario válido mayor o igual a cero.";
            return;
        }

        if (!TryParseNonNegativeDecimal(LineDiscountPercentText, out var discountPct) || discountPct > 100m)
        {
            LinePriceError = "El descuento porcentual debe estar entre 0 y 100.";
            return;
        }

        decimal? customPrice = newUnitPrice != _priceEditingLine.Product.SalePrice
            ? newUnitPrice
            : null;

        _priceEditingLine.SetPriceAdjustment(customPrice, discountPct > 0m ? discountPct : null);
        ActiveTicket.NotifyTotalsChanged();

        IsLinePriceModalOpen = false;
        _priceEditingLine = null;
        RequestSearchFocusIfManual();
    }

    // --- Ticket Notes Modal ("Comentarios en ticket") ---

    [RelayCommand]
    private void OpenNotesModal()
    {
        TicketNotesInput = ActiveTicket?.Notes ?? string.Empty;
        IsNotesModalOpen = true;
    }

    [RelayCommand]
    private void CancelNotesModal()
    {
        IsNotesModalOpen = false;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ConfirmNotesModal()
    {
        if (ActiveTicket is not null)
        {
            ActiveTicket.Notes = string.IsNullOrWhiteSpace(TicketNotesInput)
                ? null
                : TicketNotesInput.Trim();
        }

        IsNotesModalOpen = false;
        RequestSearchFocusIfManual();
    }

    // --- Customers / Sellers / Tables Modal ---

    [RelayCommand]
    private void OpenAssignModal()
    {
        CustomerSearchText = string.Empty;
        NewCustomerName = string.Empty;
        NewCustomerPhone = string.Empty;
        NewCustomerEmail = string.Empty;
        CustomerError = null;
        ClearCustomerOptions();
        NotifyAssignedCustomerChanged();
        IsAssignModalOpen = true;
    }

    [RelayCommand]
    private void CancelAssignModal()
    {
        IsAssignModalOpen = false;
        CustomerError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void ClearAssignedCustomer()
    {
        if (ActiveTicket is not null)
        {
            ActiveTicket.AssignedCustomer = null;
        }

        NotifyAssignedCustomerChanged();
        IsAssignModalOpen = false;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private async Task QuickCreateCustomerAsync()
    {
        CustomerError = null;
        var result = await _customersHandler.CreateAsync(new QuickCreateCustomerRequest(
            Name: NewCustomerName,
            Phone: string.IsNullOrWhiteSpace(NewCustomerPhone) ? null : NewCustomerPhone,
            Email: string.IsNullOrWhiteSpace(NewCustomerEmail) ? null : NewCustomerEmail));

        if (result.IsFailure)
        {
            CustomerError = result.Error.Message;
            return;
        }

        if (ActiveTicket is not null)
        {
            ActiveTicket.AssignedCustomer = result.Value;
        }

        NotifyAssignedCustomerChanged();
        IsAssignModalOpen = false;
        RequestSearchFocusIfManual();
    }

    private async Task DebouncedLoadCustomerOptionsAsync()
    {
        var version = ++_customerSearchVersion;
        var token = ReplaceCts(ref _customerSearchCts);
        try
        {
            await Task.Delay(180, token);
            if (version != _customerSearchVersion || !IsAssignModalOpen || token.IsCancellationRequested)
            {
                return;
            }

            await LoadCustomerOptionsCoreAsync(version, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ClearCustomerOptions()
    {
        _customerSearchVersion++;
        CancelAndDisposeCts(ref _customerSearchCts);
        CustomerOptions.Clear();
        OnPropertyChanged(nameof(HasCustomerOptions));
        OnPropertyChanged(nameof(ShowNoCustomerMatches));
    }

    private async Task LoadCustomerOptionsCoreAsync(int version, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(CustomerSearchText))
        {
            ClearCustomerOptions();
            return;
        }

        var items = await _customersHandler.SearchAsync(CustomerSearchText, cancellationToken: cancellationToken);
        if (version != _customerSearchVersion || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var currentId = ActiveTicket?.AssignedCustomer?.Id;

        CustomerOptions.Clear();
        foreach (var item in items)
        {
            CustomerOptions.Add(new PosCustomerOptionViewModel(
                item,
                isAssigned: currentId == item.Id,
                onSelect: AssignCustomer));
        }

        OnPropertyChanged(nameof(HasCustomerOptions));
        OnPropertyChanged(nameof(ShowNoCustomerMatches));
    }

    private void AssignCustomer(CustomerLookupDto customer)
    {
        if (ActiveTicket is not null)
        {
            ActiveTicket.AssignedCustomer = customer;
        }

        NotifyAssignedCustomerChanged();
        IsAssignModalOpen = false;
        RequestSearchFocusIfManual();
    }

    private void NotifyAssignedCustomerChanged()
    {
        OnPropertyChanged(nameof(HasAssignedCustomer));
        OnPropertyChanged(nameof(AssignedCustomerDisplay));
    }

    // --- Payment Modal ---

    [RelayCommand]
    private void OpenPaymentModal()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty || IsProcessingSale)
        {
            return;
        }

        if (ActiveShift is null)
        {
            BeginOpenShiftPrompt("Abre una caja registradora antes de cobrar.");
            return;
        }

        PaymentError = null;
        var initialCash = ActiveTicket.ParsedReceivedCash is > 0m
            ? ActiveTicket.ParsedReceivedCash.Value
            : ActiveTicket.Total;
        CashInputText = initialCash.ToString("0.00", CultureInfo.InvariantCulture);
        CardInputText = string.Empty;
        TransferInputText = string.Empty;
        OnPropertyChanged(nameof(PaymentTotalText));
        RecalculatePaymentSummary();
        IsPaymentModalOpen = true;
    }

    [RelayCommand]
    private void CancelPaymentModal()
    {
        IsPaymentModalOpen = false;
        PaymentError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private void SetQuickCash(string amountKey)
    {
        if (ActiveTicket is null)
        {
            return;
        }

        CardInputText = string.Empty;
        TransferInputText = string.Empty;

        CashInputText = string.Equals(amountKey, "exact", StringComparison.OrdinalIgnoreCase)
            ? ActiveTicket.Total.ToString("0.00", CultureInfo.InvariantCulture)
            : amountKey;
    }

    [RelayCommand]
    private async Task ConfirmPaymentAsync()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty || IsProcessingSale)
        {
            return;
        }

        PaymentError = null;
        if (!TryParseNonNegativeDecimal(CashInputText, out var cash) ||
            !TryParseNonNegativeDecimal(CardInputText, out var card) ||
            !TryParseNonNegativeDecimal(TransferInputText, out var transfer))
        {
            PaymentError = "Verifica que los importes de pago sean números válidos.";
            return;
        }

        await ExecuteSaleAsync(cash, card, transfer, closePaymentModal: true);
    }

    [RelayCommand]
    private async Task QuickPayAsync()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty || IsProcessingSale)
        {
            return;
        }

        if (ActiveTicket.ParsedReceivedCash is decimal received && received >= ActiveTicket.Total)
        {
            await ExecuteSaleAsync(
                cashAmount: received,
                cardAmount: 0m,
                transferAmount: 0m,
                closePaymentModal: false,
                isQuickPayExact: false);
            return;
        }

        await ExecuteSaleAsync(
            cashAmount: 0m,
            cardAmount: 0m,
            transferAmount: 0m,
            closePaymentModal: false,
            isQuickPayExact: true);
    }

    // --- Cash Register Modals ---

    [RelayCommand]
    private void OpenShiftPrompt() => BeginOpenShiftPrompt(errorMessage: null);

    [RelayCommand]
    private void CancelOpenShiftModal()
    {
        if (IsCashBusy)
        {
            return;
        }

        IsOpenShiftModalOpen = false;
        OpenShiftError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private async Task ConfirmOpenShiftAsync()
    {
        if (IsCashBusy)
        {
            return;
        }

        OpenShiftError = null;
        if (!TryParseNonNegativeDecimal(OpeningFundInputText, out var openingFund))
        {
            OpenShiftError = "Ingresa un fondo inicial válido mayor o igual a cero.";
            return;
        }

        IsCashBusy = true;
        try
        {
            var result = await _openCashRegister.HandleAsync(new OpenCashRegisterRequest(openingFund));
            if (result.IsFailure)
            {
                OpenShiftError = result.Error.Message;
                await RefreshActiveShiftAsync();
                return;
            }

            ActiveShift = result.Value;
            IsOpenShiftModalOpen = false;
            SetFeedback($"Caja {ActiveShift.FolioDisplay} abierta con ${ActiveShift.OpeningFund.ToString("N2", CultureInfo.InvariantCulture)}.", isError: false);
            RequestSearchFocusIfManual();
        }
        finally
        {
            IsCashBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenDepositModalAsync()
    {
        await RefreshActiveShiftAsync();
        if (ActiveShift is null)
        {
            BeginOpenShiftPrompt("Abre una caja registradora antes de agregar efectivo.");
            return;
        }

        DepositAmountText = string.Empty;
        DepositConceptText = string.Empty;
        DepositNotesText = string.Empty;
        PrintDepositReceipt = false;
        DepositError = null;
        IsDepositModalOpen = true;
    }

    [RelayCommand]
    private void CancelDepositModal()
    {
        if (IsCashBusy)
        {
            return;
        }

        IsDepositModalOpen = false;
        DepositError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private async Task ConfirmDepositAsync()
    {
        if (ActiveShift is null || IsCashBusy)
        {
            return;
        }

        DepositError = null;
        if (!TryParsePositiveDecimal(DepositAmountText, out var amount))
        {
            DepositError = "Ingresa un importe válido mayor a cero.";
            return;
        }

        IsCashBusy = true;
        try
        {
            var concept = string.IsNullOrWhiteSpace(DepositConceptText)
                ? "Depósito de efectivo en caja"
                : DepositConceptText.Trim();

            var result = await _depositCash.HandleAsync(new DepositCashRequest(
                ShiftId: ActiveShift.ShiftId,
                Amount: amount,
                Concept: concept,
                Notes: DepositNotesText));

            if (result.IsFailure)
            {
                DepositError = result.Error.Message;
                return;
            }

            var shiftFolio = ActiveShift.FolioDisplay;
            var shouldPrint = PrintDepositReceipt;
            IsDepositModalOpen = false;
            await RefreshActiveShiftAsync();
            SetFeedback($"Depósito de ${amount.ToString("N2", CultureInfo.InvariantCulture)} registrado en caja {shiftFolio}.", isError: false);
            if (shouldPrint && _ticketPrintWorkflow is not null)
            {
                await _ticketPrintWorkflow.PrintOrPreviewCashMovementAsync(result.Value, shiftFolio);
            }

            RequestSearchFocusIfManual();
        }
        finally
        {
            IsCashBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenWithdrawModalAsync()
    {
        await RefreshActiveShiftAsync();
        if (ActiveShift is null)
        {
            BeginOpenShiftPrompt("Abre una caja registradora antes de retirar efectivo.");
            return;
        }

        WithdrawError = null;
        WithdrawNotesText = string.Empty;
        WithdrawConceptText = string.Empty;
        PrintWithdrawReceipt = false;

        var purchases = await _getUnpaidPurchases.HandleAsync();
        UnpaidPurchases.Clear();
        foreach (var p in purchases)
        {
            UnpaidPurchases.Add(p);
        }

        var categories = await _getExpenseCategories.HandleAsync();
        WithdrawExpenseCategories.Clear();
        WithdrawExpenseCategories.Add(NoExpenseCategoryOption);
        foreach (var cat in categories)
        {
            WithdrawExpenseCategories.Add(new PosExpenseCategoryOption(cat.Id, cat.Name));
        }

        SelectedWithdrawExpenseCategory = WithdrawExpenseCategories.FirstOrDefault() ?? NoExpenseCategoryOption;
        SelectedUnpaidPurchase = UnpaidPurchases.FirstOrDefault();

        OnPropertyChanged(nameof(HasUnpaidPurchases));
        OnPropertyChanged(nameof(HasNoUnpaidPurchases));

        SetWithdrawReason(UnpaidPurchases.Count > 0 ? "purchase" : "expense");
        IsWithdrawModalOpen = true;
    }

    [RelayCommand]
    private void SetWithdrawReason(string reasonKey)
    {
        WithdrawError = null;
        WithdrawReason = reasonKey switch
        {
            "purchase" => CashWithdrawalReason.PurchasePayment,
            "expense" => CashWithdrawalReason.OperatingExpense,
            _ => CashWithdrawalReason.GeneralWithdrawal,
        };

        if (IsWithdrawPurchaseMode)
        {
            WithdrawAmountText = SelectedUnpaidPurchase is not null
                ? SelectedUnpaidPurchase.Total.ToString("0.00", CultureInfo.InvariantCulture)
                : string.Empty;
        }
        else
        {
            WithdrawAmountText = string.Empty;
        }
    }

    [RelayCommand]
    private void CancelWithdrawModal()
    {
        if (IsCashBusy)
        {
            return;
        }

        IsWithdrawModalOpen = false;
        WithdrawError = null;
        RequestSearchFocusIfManual();
    }

    [RelayCommand]
    private async Task ConfirmWithdrawAsync()
    {
        if (ActiveShift is null || IsCashBusy)
        {
            return;
        }

        WithdrawError = null;
        decimal amount;
        Guid? purchaseId = null;
        Guid? expenseCategoryId = null;
        string concept;

        if (IsWithdrawPurchaseMode)
        {
            if (SelectedUnpaidPurchase is null)
            {
                WithdrawError = "Selecciona una compra concluida pendiente de pago.";
                return;
            }

            purchaseId = SelectedUnpaidPurchase.Id;
            amount = SelectedUnpaidPurchase.Total;
            concept = $"Pago de compra {SelectedUnpaidPurchase.FolioDisplay}";
        }
        else
        {
            if (!TryParsePositiveDecimal(WithdrawAmountText, out amount))
            {
                WithdrawError = "Ingresa un importe válido mayor a cero.";
                return;
            }

            concept = WithdrawConceptText.Trim();
            if (string.IsNullOrWhiteSpace(concept))
            {
                WithdrawError = IsWithdrawExpenseMode
                    ? "Ingresa el concepto del gasto operativo."
                    : "Ingresa el concepto o motivo del retiro.";
                return;
            }

            if (IsWithdrawExpenseMode)
            {
                expenseCategoryId = SelectedWithdrawExpenseCategory?.Id;
            }
        }

        IsCashBusy = true;
        try
        {
            var result = await _withdrawCash.HandleAsync(new WithdrawCashRequest(
                ShiftId: ActiveShift.ShiftId,
                Reason: WithdrawReason,
                Amount: amount,
                Concept: concept,
                Notes: WithdrawNotesText,
                PurchaseId: purchaseId,
                ExpenseCategoryId: expenseCategoryId));

            if (result.IsFailure)
            {
                WithdrawError = result.Error.Message;
                return;
            }

            var shiftFolio = ActiveShift.FolioDisplay;
            var shouldPrint = PrintWithdrawReceipt;
            IsWithdrawModalOpen = false;
            await RefreshActiveShiftAsync();
            var suffix = IsWithdrawExpenseMode ? " y registrado en Gastos" : string.Empty;
            SetFeedback($"Retiro de ${result.Value.Amount.ToString("N2", CultureInfo.InvariantCulture)} aplicado en caja{suffix}.", isError: false);
            if (shouldPrint && _ticketPrintWorkflow is not null)
            {
                await _ticketPrintWorkflow.PrintOrPreviewCashMovementAsync(result.Value, shiftFolio);
            }

            RequestSearchFocusIfManual();
        }
        finally
        {
            IsCashBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenCloseShiftModalAsync()
    {
        await RefreshActiveShiftAsync();
        if (ActiveShift is null)
        {
            BeginOpenShiftPrompt("No tienes una caja abierta para cerrar.");
            return;
        }

        var detail = await _getCutDetail.HandleAsync(ActiveShift.ShiftId);
        if (detail is null)
        {
            SetFeedback("No se pudo cargar el detalle de la caja abierta.", isError: true);
            return;
        }

        CutModal.OpenDetail(detail, startInClosingMode: true);
    }

    public async Task RefreshActiveShiftAsync()
        => ActiveShift = await _getActiveCashRegister.HandleAsync();

    private async Task EnsureActiveShiftOnEntryAsync()
    {
        var suppressPrompt = _suppressNextOpenShiftPrompt;
        _suppressNextOpenShiftPrompt = false;

        await RefreshActiveShiftAsync();
        if (ActiveShift is null && !HasOpenModal && !suppressPrompt)
        {
            BeginOpenShiftPrompt(errorMessage: null);
        }
    }

    private void BeginOpenShiftPrompt(string? errorMessage)
    {
        OpeningFundInputText = "0.00";
        OpenShiftError = errorMessage;
        IsOpenShiftModalOpen = true;
    }

    public bool CloseActiveOverlayIfAny()
    {
        if (CutModal.IsOpen)
        {
            CutModal.Close();
            return true;
        }

        if (IsWithdrawModalOpen)
        {
            CancelWithdrawModal();
            return true;
        }

        if (IsDepositModalOpen)
        {
            CancelDepositModal();
            return true;
        }

        if (IsOpenShiftModalOpen)
        {
            CancelOpenShiftModal();
            return true;
        }

        if (IsPaymentModalOpen)
        {
            CancelPaymentModal();
            return true;
        }

        if (IsBulkModalOpen)
        {
            CancelBulkModal();
            return true;
        }

        if (IsLinePriceModalOpen)
        {
            CancelLinePriceModal();
            return true;
        }

        if (IsNotesModalOpen)
        {
            CancelNotesModal();
            return true;
        }

        if (IsAssignModalOpen)
        {
            CancelAssignModal();
            return true;
        }

        if (IsQuotationModalOpen)
        {
            CancelQuotationModal();
            return true;
        }

        if (IsSearchDropdownOpen)
        {
            CloseSearchDropdown();
            return true;
        }

        if (HasSearchNotFoundNotice)
        {
            ClearSearchNotFoundNotice();
            return true;
        }

        return false;
    }

    public bool HasOpenModal =>
        CutModal.IsOpen ||
        IsOpenShiftModalOpen ||
        IsDepositModalOpen ||
        IsWithdrawModalOpen ||
        IsPaymentModalOpen ||
        IsBulkModalOpen ||
        IsLinePriceModalOpen ||
        IsNotesModalOpen ||
        IsAssignModalOpen ||
        IsQuotationModalOpen;

    private async Task ExecuteSaleAsync(
        decimal cashAmount,
        decimal cardAmount,
        decimal transferAmount,
        bool closePaymentModal,
        bool isQuickPayExact = false)
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty)
        {
            return;
        }

        if (ActiveShift is null)
        {
            await RefreshActiveShiftAsync();
            if (ActiveShift is null)
            {
                BeginOpenShiftPrompt("Abre una caja registradora antes de cobrar.");
                return;
            }
        }

        IsProcessingSale = true;
        try
        {
            var items = ActiveTicket.Lines
                .Select(l => new CompleteSaleItemRequest(
                    ProductId: l.ProductId,
                    Quantity: l.Quantity,
                    CustomUnitPrice: l.CustomUnitPrice,
                    DiscountPercent: l.DiscountPercent))
                .ToList();

            var result = await _completeSale.HandleAsync(new CompleteSaleRequest(
                Items: items,
                CashAmount: cashAmount,
                CardAmount: cardAmount,
                TransferAmount: transferAmount,
                CustomerId: ActiveTicket.AssignedCustomer?.Id,
                Notes: ActiveTicket.Notes,
                IsQuickPayExact: isQuickPayExact,
                CashRegisterShiftId: ActiveShift.ShiftId,
                SourceQuotationId: ActiveTicket.QuotationId));

            if (result.IsFailure)
            {
                if (closePaymentModal)
                {
                    PaymentError = result.Error.Message;
                }
                else
                {
                    SetFeedback(result.Error.Message, isError: true);
                }

                return;
            }

            var completed = result.Value;
            if (closePaymentModal)
            {
                IsPaymentModalOpen = false;
            }

            if (_session.Tickets.Count > 1)
            {
                var finishedTab = ActiveTicket;
                _session.Tickets.Remove(finishedTab);
                SelectTicket(_session.Tickets[0]);
            }
            else
            {
                ActiveTicket.Clear();
                NotifyAssignedCustomerChanged();
            }

            var changeNote = completed.ChangeAmount > 0m
                ? $" · Cambio: ${completed.ChangeAmount.ToString("N2", CultureInfo.InvariantCulture)}"
                : string.Empty;

            SetFeedback(
                $"Venta {completed.FolioDisplay} registrada · Total: ${completed.Total.ToString("N2", CultureInfo.InvariantCulture)}{changeNote}",
                isError: false);

            await RefreshActiveShiftAsync();
            await LoadGroupCatalogAsync();

            if (PrintTicketOnSale && _ticketPrintWorkflow is not null)
            {
                await _ticketPrintWorkflow.PrintOrPreviewSaleAsync(completed.SaleId, isReprint: false);
            }

            RequestSearchFocusIfManual();
        }
        finally
        {
            IsProcessingSale = false;
        }
    }

    private void HandleProductTap(PosProductDto product)
    {
        ClearSearchNotFoundNotice();
        IsSearchDropdownOpen = false;

        if (ActiveTicket is null)
        {
            return;
        }

        if (product.IsBulkUnit)
        {
            OpenBulkModal(product, editingLine: null);
            return;
        }

        ActiveTicket.AddOrIncrement(product, 1m);
        RequestSearchFocusIfManual();
    }

    private void HandleSearchResultTap(PosProductDto product)
    {
        ClearSearchSilent();
        HandleProductTap(product);
    }

    private void OpenBulkModal(PosProductDto product, PosCartLine? editingLine)
    {
        _bulkTargetProduct = product;
        _bulkEditingLine = editingLine;
        BulkProductName = product.Name;
        BulkUnitSymbol = product.UnitSymbol;
        BulkUnitPriceText = $"${product.SalePrice.ToString("N2", CultureInfo.InvariantCulture)} / {product.UnitSymbol}";
        IsBulkByAmountMode = product.IsBulkUnit && editingLine is null;
        BulkInputText = editingLine is not null
            ? editingLine.Quantity.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;
        BulkError = null;
        UpdateBulkPreview();
        IsBulkModalOpen = true;
    }

    private void UpdateBulkPreview()
    {
        if (_bulkTargetProduct is null || !TryParsePositiveDecimal(BulkInputText, out var parsed))
        {
            BulkPreviewText = string.Empty;
            return;
        }

        if (IsBulkByAmountMode)
        {
            if (_bulkTargetProduct.SalePrice <= 0m)
            {
                BulkPreviewText = string.Empty;
                return;
            }

            var qty = Math.Round(parsed / _bulkTargetProduct.SalePrice, 4, MidpointRounding.AwayFromZero);
            BulkPreviewText = $"Equivale a {qty.ToString("0.####", CultureInfo.InvariantCulture)} {BulkUnitSymbol} · Total: ${parsed.ToString("N2", CultureInfo.InvariantCulture)}";
        }
        else
        {
            var total = Math.Round(parsed * _bulkTargetProduct.SalePrice, 2, MidpointRounding.AwayFromZero);
            BulkPreviewText = $"Total: ${total.ToString("N2", CultureInfo.InvariantCulture)}";
        }
    }

    private void RecalculatePaymentSummary()
    {
        var total = ActiveTicket?.Total ?? 0m;
        var cash = TryParseNonNegativeDecimal(CashInputText, out var parsedCash) ? parsedCash : 0m;
        var card = TryParseNonNegativeDecimal(CardInputText, out var parsedCard) ? parsedCard : 0m;
        var transfer = TryParseNonNegativeDecimal(TransferInputText, out var parsedTransfer) ? parsedTransfer : 0m;

        var received = Math.Round(cash + card + transfer, 2, MidpointRounding.AwayFromZero);
        if (received >= total)
        {
            var change = Math.Round(received - total, 2, MidpointRounding.AwayFromZero);
            IsPaymentSufficient = true;
            PaymentChangeText = $"${change.ToString("N2", CultureInfo.InvariantCulture)}";
            PaymentRemainingText = string.Empty;
        }
        else
        {
            var missing = Math.Round(total - received, 2, MidpointRounding.AwayFromZero);
            IsPaymentSufficient = false;
            PaymentChangeText = "$0.00";
            PaymentRemainingText = $"Faltan ${missing.ToString("N2", CultureInfo.InvariantCulture)}";
        }
    }

    private async Task DebouncedSearchDropdownAsync(string? query)
    {
        var version = ++_searchVersion;
        var trimmed = query?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            CancelAndDisposeCts(ref _searchCts);
            SearchResults.Clear();
            _hasUserMovedSearchSelection = false;
            SetHighlightedSearchIndex(-1, userInitiated: false);
            IsSearchEmptyResult = false;
            SearchEmptyResultMessage = string.Empty;
            IsSearchDropdownOpen = false;
            OnPropertyChanged(nameof(HasSearchResults));
            return;
        }

        var token = ReplaceCts(ref _searchCts);
        try
        {
            await Task.Delay(180, token);
            if (version != _searchVersion || IsBarcodeScannerMode || token.IsCancellationRequested)
            {
                return;
            }

            var matches = await _getCatalog.SearchAsync(trimmed, limit: 12, cancellationToken: token);
            if (version != _searchVersion || IsBarcodeScannerMode || token.IsCancellationRequested)
            {
                return;
            }

            SearchResults.Clear();
            foreach (var product in matches)
            {
                SearchResults.Add(new PosProductCardViewModel(product, HandleSearchResultTap));
            }

            _hasUserMovedSearchSelection = false;
            SetHighlightedSearchIndex(SearchResults.Count > 0 ? 0 : -1, userInitiated: false);
            OnPropertyChanged(nameof(HasSearchResults));

            if (SearchResults.Count > 0)
            {
                IsSearchEmptyResult = false;
                SearchEmptyResultMessage = string.Empty;
            }
            else
            {
                IsSearchEmptyResult = true;
                SearchEmptyResultMessage = $"Sin resultados para \"{trimmed}\"";
            }

            IsSearchDropdownOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadGroupCatalogAsync()
    {
        var version = ++_catalogLoadVersion;
        var token = ReplaceCts(ref _catalogLoadCts);
        IsLoadingCatalog = true;
        try
        {
            var catalog = await _getCatalog.HandleAsync(
                searchText: null,
                salesGroupId: _selectedGroupId,
                defaultToFirstGroup: true,
                cancellationToken: token);

            if (version != _catalogLoadVersion || token.IsCancellationRequested)
            {
                return;
            }

            _selectedGroupId = catalog.SelectedSalesGroupId;
            RebuildGroupChips(catalog.SalesGroups);

            GroupProducts.Clear();
            if (_selectedGroupId.HasValue)
            {
                foreach (var product in catalog.Products)
                {
                    GroupProducts.Add(new PosProductCardViewModel(product, HandleProductTap));
                }
            }

            OnPropertyChanged(nameof(HasGroupProducts));
            OnPropertyChanged(nameof(IsGroupProductsEmpty));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (version == _catalogLoadVersion)
            {
                IsLoadingCatalog = false;
            }
        }
    }

    private void RebuildGroupChips(IReadOnlyList<SalesGroupLookupDto> groups)
    {
        var desiredIds = groups.Select(g => g.Id).ToList();
        if (GroupChips.Count == desiredIds.Count &&
            GroupChips.Select(c => c.GroupId).SequenceEqual(desiredIds))
        {
            foreach (var chip in GroupChips)
            {
                chip.IsSelected = chip.GroupId == _selectedGroupId;
            }

            return;
        }

        GroupChips.Clear();
        foreach (var g in groups)
        {
            GroupChips.Add(new PosGroupFilterChip(g.Id, g.Name, SelectGroupChip)
            {
                IsSelected = _selectedGroupId == g.Id,
            });
        }
    }

    private void SelectGroupChip(PosGroupFilterChip chip)
    {
        _selectedGroupId = chip.GroupId;
        foreach (var c in GroupChips)
        {
            c.IsSelected = ReferenceEquals(c, chip);
        }

        _ = LoadGroupCatalogAsync();
    }

    private void EnsureAtLeastOneTicket()
    {
        if (_session.Tickets.Count == 0)
        {
            _session.Tickets.Add(CreateTicketTab());
        }
    }

    private PosTicketTab CreateTicketTab()
        => new(
            _session.TakeNextTicketNumber(),
            onSelect: SelectTicket,
            onClose: CloseTicket,
            onEditLineQuantity: line => OpenBulkModal(line.Product, line),
            onEditLinePrice: OpenLinePriceModal);

    private void SelectTicket(PosTicketTab tab)
    {
        foreach (var t in _session.Tickets)
        {
            t.IsActive = ReferenceEquals(t, tab);
        }

        _session.ActiveTicket = tab;
        ActiveTicket = tab;
        OnPropertyChanged(nameof(PaymentTotalText));
        NotifyAssignedCustomerChanged();
    }

    private void CloseTicket(PosTicketTab tab)
    {
        if (_session.Tickets.Count <= 1)
        {
            tab.Clear();
            return;
        }

        var index = _session.Tickets.IndexOf(tab);
        _session.Tickets.Remove(tab);

        if (ReferenceEquals(ActiveTicket, tab))
        {
            var nextIndex = Math.Clamp(index, 0, _session.Tickets.Count - 1);
            SelectTicket(_session.Tickets[nextIndex]);
        }
    }

    private void ClearSearchSilent()
    {
        _searchVersion++;
        CancelAndDisposeCts(ref _searchCts);
        _suppressSearchReload = true;
        SearchText = string.Empty;
        _suppressSearchReload = false;
        SearchResults.Clear();
        _hasUserMovedSearchSelection = false;
        _highlightedSearchIndex = -1;
        IsSearchEmptyResult = false;
        SearchEmptyResultMessage = string.Empty;
        IsSearchDropdownOpen = false;
        OnPropertyChanged(nameof(HasSearchResults));
    }

    private static CancellationToken ReplaceCts(ref CancellationTokenSource? slot)
    {
        slot?.Cancel();
        slot?.Dispose();
        var next = new CancellationTokenSource();
        slot = next;
        return next.Token;
    }

    private static void CancelAndDisposeCts(ref CancellationTokenSource? slot)
    {
        slot?.Cancel();
        slot?.Dispose();
        slot = null;
    }

    private void ShowSearchNotFoundNotice(string message)
    {
        var version = ++_notFoundNoticeVersion;
        SearchNotFoundMessage = message;
        _ = AutoDismissSearchNotFoundNoticeAsync(version);
    }

    private void ClearSearchNotFoundNotice()
    {
        _notFoundNoticeVersion++;
        SearchNotFoundMessage = null;
    }

    private async Task AutoDismissSearchNotFoundNoticeAsync(int version)
    {
        await Task.Delay(3500);
        if (_notFoundNoticeVersion == version)
        {
            SearchNotFoundMessage = null;
        }
    }

    private void SetHighlightedSearchIndex(int index, bool userInitiated)
    {
        _highlightedSearchIndex = index;
        if (userInitiated)
        {
            _hasUserMovedSearchSelection = true;
        }

        for (var i = 0; i < SearchResults.Count; i++)
        {
            SearchResults[i].IsHighlighted = i == index;
        }

        if (index >= 0)
        {
            HighlightedSearchIndexChanged?.Invoke(this, index);
        }
    }

    private void RequestSearchFocusIfManual()
    {
        if (IsManualSearchMode)
        {
            FocusSearchRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SetFeedback(string message, bool isError)
    {
        if (isError)
        {
            _toast.ShowError(message);
        }
        else
        {
            _toast.ShowSuccess(message);
        }
    }

    private static bool TryParsePositiveDecimal(string? text, out decimal value)
    {
        var normalized = (text ?? string.Empty).Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value > 0m;
    }

    private static bool TryParseNonNegativeDecimal(string? text, out decimal value)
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
