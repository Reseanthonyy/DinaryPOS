using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Pos;

public sealed partial class PosViewModel : PageViewModelBase
{
    private readonly PosSessionState _session;
    private readonly GetPosCatalogHandler _getCatalog;
    private readonly CompleteSaleHandler _completeSale;

    private Guid? _selectedGroupId;
    private bool _suppressSearchReload;
    private PosProductDto? _bulkTargetProduct;
    private PosCartLine? _bulkEditingLine;

    [ObservableProperty]
    private PosTicketTab? _activeTicket;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoadingCatalog;

    [ObservableProperty]
    private bool _isProcessingSale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFeedback))]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackError;

    // Bulk quantity / amount calculator modal ("Calcular cantidad por precio")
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

    // Payment modal ("Pago")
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

    public PosViewModel(
        PosSessionState session,
        GetPosCatalogHandler getCatalog,
        CompleteSaleHandler completeSale)
    {
        _session = session;
        _getCatalog = getCatalog;
        _completeSale = completeSale;

        EnsureAtLeastOneTicket();
        SelectTicket(_session.ActiveTicket ?? _session.Tickets[0]);
    }

    public override string ModuleKey => "pos";

    public override string Title => "Punto de Venta";

    public override string Subtitle => "Cobro rápido, múltiples tickets en espera y accesos por grupos de venta.";

    public override string IconData => AppIcons.Pos;

    public override string StatusLabel => "Activo";

    public ObservableCollection<PosTicketTab> Tickets => _session.Tickets;

    public ObservableCollection<PosGroupFilterChip> GroupChips { get; } = [];

    public ObservableCollection<PosProductCardViewModel> CatalogProducts { get; } = [];

    public bool HasCatalogProducts => CatalogProducts.Count > 0;

    public bool IsCatalogEmpty => !IsLoadingCatalog && CatalogProducts.Count == 0;

    public bool HasFeedback => !string.IsNullOrWhiteSpace(FeedbackMessage);

    public bool HasBulkError => !string.IsNullOrWhiteSpace(BulkError);

    public bool IsBulkByQuantityMode => !IsBulkByAmountMode;

    public string BulkInputLabel => IsBulkByAmountMode
        ? "Importe a cobrar ($)"
        : $"Cantidad ({BulkUnitSymbol})";

    public string BulkInputPlaceholder => IsBulkByAmountMode
        ? "Ej. 40"
        : $"Ej. 0.5";

    public bool HasPaymentError => !string.IsNullOrWhiteSpace(PaymentError);

    public string PaymentTotalText => ActiveTicket?.TotalText ?? "$0.00";

    public event EventHandler? FocusSearchRequested;

    public override void OnNavigatedTo()
    {
        _ = LoadCatalogAsync();
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressSearchReload)
        {
            _ = LoadCatalogAsync();
        }
    }

    partial void OnIsLoadingCatalogChanged(bool value) => OnPropertyChanged(nameof(IsCatalogEmpty));

    partial void OnBulkInputTextChanged(string value) => UpdateBulkPreview();

    partial void OnIsBulkByAmountModeChanged(bool value) => UpdateBulkPreview();

    partial void OnCashInputTextChanged(string value) => RecalculatePaymentSummary();

    partial void OnCardInputTextChanged(string value) => RecalculatePaymentSummary();

    partial void OnTransferInputTextChanged(string value) => RecalculatePaymentSummary();

    [RelayCommand]
    private void NewTicket()
    {
        var tab = CreateTicketTab();
        _session.Tickets.Add(tab);
        SelectTicket(tab);
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearActiveTicket()
    {
        ActiveTicket?.Clear();
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void DismissFeedback()
    {
        FeedbackMessage = null;
        IsFeedbackError = false;
    }

    [RelayCommand]
    private async Task SubmitSearchAsync()
    {
        var text = SearchText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        // 1. Exact barcode match (hardware scanner flow)
        var exact = await _getCatalog.FindByBarcodeAsync(text);
        if (exact is not null)
        {
            ClearSearchSilent();
            HandleProductTap(exact);
            _ = LoadCatalogAsync();
            return;
        }

        // 2. If only 1 product matches the current search, add it directly
        if (CatalogProducts.Count == 1)
        {
            var single = CatalogProducts[0].Product;
            ClearSearchSilent();
            HandleProductTap(single);
            _ = LoadCatalogAsync();
        }
    }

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
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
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
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenPaymentModal()
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty || IsProcessingSale)
        {
            return;
        }

        PaymentError = null;
        CashInputText = ActiveTicket.Total.ToString("0.00", CultureInfo.InvariantCulture);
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
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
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

        if (string.Equals(amountKey, "exact", StringComparison.OrdinalIgnoreCase))
        {
            CashInputText = ActiveTicket.Total.ToString("0.00", CultureInfo.InvariantCulture);
            return;
        }

        CashInputText = amountKey;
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

        await ExecuteSaleAsync(
            cashAmount: ActiveTicket.Total,
            cardAmount: 0m,
            transferAmount: 0m,
            closePaymentModal: false);
    }

    private async Task ExecuteSaleAsync(
        decimal cashAmount,
        decimal cardAmount,
        decimal transferAmount,
        bool closePaymentModal)
    {
        if (ActiveTicket is null || ActiveTicket.IsEmpty)
        {
            return;
        }

        IsProcessingSale = true;
        try
        {
            var items = ActiveTicket.Lines
                .Select(l => new CompleteSaleItemRequest(l.ProductId, l.Quantity))
                .ToList();

            var result = await _completeSale.HandleAsync(new CompleteSaleRequest(
                Items: items,
                CashAmount: cashAmount,
                CardAmount: cardAmount,
                TransferAmount: transferAmount));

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

            // Close extra tab after sale, or clear if it's the only tab
            if (_session.Tickets.Count > 1)
            {
                var finishedTab = ActiveTicket;
                _session.Tickets.Remove(finishedTab);
                SelectTicket(_session.Tickets[0]);
            }
            else
            {
                ActiveTicket.Clear();
            }

            var changeNote = completed.ChangeAmount > 0m
                ? $" · Cambio: ${completed.ChangeAmount.ToString("N2", CultureInfo.InvariantCulture)}"
                : string.Empty;

            SetFeedback(
                $"Venta {completed.FolioDisplay} registrada · Total: ${completed.Total.ToString("N2", CultureInfo.InvariantCulture)}{changeNote}",
                isError: false);

            await LoadCatalogAsync();
            FocusSearchRequested?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsProcessingSale = false;
        }
    }

    private void HandleProductTap(PosProductDto product)
    {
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
        FocusSearchRequested?.Invoke(this, EventArgs.Empty);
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

    private async Task LoadCatalogAsync()
    {
        IsLoadingCatalog = true;
        try
        {
            // When searching by text, search across all active products; otherwise filter by selected group
            var groupFilter = string.IsNullOrWhiteSpace(SearchText) ? _selectedGroupId : null;
            var catalog = await _getCatalog.HandleAsync(SearchText, groupFilter);

            RebuildGroupChips(catalog.SalesGroups);

            CatalogProducts.Clear();
            foreach (var product in catalog.Products)
            {
                CatalogProducts.Add(new PosProductCardViewModel(product, HandleProductTap));
            }

            OnPropertyChanged(nameof(HasCatalogProducts));
            OnPropertyChanged(nameof(IsCatalogEmpty));
        }
        finally
        {
            IsLoadingCatalog = false;
        }
    }

    private void RebuildGroupChips(IReadOnlyList<DinaryPOS.Application.Features.Inventory.GetInventoryLookups.SalesGroupLookupDto> groups)
    {
        var desiredIds = new List<Guid?> { null };
        desiredIds.AddRange(groups.Select(g => (Guid?)g.Id));

        if (GroupChips.Count == desiredIds.Count &&
            GroupChips.Select(c => c.GroupId).SequenceEqual(desiredIds))
        {
            return;
        }

        GroupChips.Clear();
        GroupChips.Add(new PosGroupFilterChip(null, "Todos", SelectGroupChip)
        {
            IsSelected = _selectedGroupId is null,
        });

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

        ClearSearchSilent();
        _ = LoadCatalogAsync();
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
            onEditLineQuantity: line => OpenBulkModal(line.Product, line));

    private void SelectTicket(PosTicketTab tab)
    {
        foreach (var t in _session.Tickets)
        {
            t.IsActive = ReferenceEquals(t, tab);
        }

        _session.ActiveTicket = tab;
        ActiveTicket = tab;
        OnPropertyChanged(nameof(PaymentTotalText));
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
        _suppressSearchReload = true;
        SearchText = string.Empty;
        _suppressSearchReload = false;
    }

    private void SetFeedback(string message, bool isError)
    {
        FeedbackMessage = message;
        IsFeedbackError = isError;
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
