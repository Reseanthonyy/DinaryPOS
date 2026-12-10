using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed record UserFilterOption(Guid? Id, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class SalesReportViewModel : PageViewModelBase
{
    private static readonly UserFilterOption AllUsersOption = new(null, "Todos los usuarios");

    private readonly GetSalesReportHandler _handler;
    private readonly CancelSaleHandler _cancelSale;
    private readonly IToastService _toast;
    private readonly GetUsersHandler? _getUsers;
    private List<SaleReportRowDto> _loadedRows = [];
    private int _loadVersion;
    private bool _suppressFilterReload;
    private Guid? _pendingActionSaleId;
    private Guid? _pendingReturnItemId;
    private decimal _pendingReturnMaxQuantity;
    private string _pendingReturnUnitSymbol = "pz";
    private string _pendingActionLabel = string.Empty;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private UserFilterOption? _selectedUserFilter = AllUsersOption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private string _datePreset = "today";

    [ObservableProperty]
    private DateTime? _customFromDate = DateTime.Today;

    [ObservableProperty]
    private DateTime? _customToDate = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolioHeader))]
    [NotifyPropertyChangedFor(nameof(DateHeader))]
    [NotifyPropertyChangedFor(nameof(CustomerHeader))]
    [NotifyPropertyChangedFor(nameof(UserHeader))]
    [NotifyPropertyChangedFor(nameof(SubtotalHeader))]
    [NotifyPropertyChangedFor(nameof(TaxHeader))]
    [NotifyPropertyChangedFor(nameof(DiscountHeader))]
    [NotifyPropertyChangedFor(nameof(TotalHeader))]
    private string _sortColumn = "date";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolioHeader))]
    [NotifyPropertyChangedFor(nameof(DateHeader))]
    [NotifyPropertyChangedFor(nameof(CustomerHeader))]
    [NotifyPropertyChangedFor(nameof(UserHeader))]
    [NotifyPropertyChangedFor(nameof(SubtotalHeader))]
    [NotifyPropertyChangedFor(nameof(TaxHeader))]
    [NotifyPropertyChangedFor(nameof(DiscountHeader))]
    [NotifyPropertyChangedFor(nameof(TotalHeader))]
    private bool _isSortAscending = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _salesCount;

    [ObservableProperty]
    private string _totalSalesText = "$0.00";

    [ObservableProperty]
    private string _totalProfitText = "$0.00";

    [ObservableProperty]
    private bool _isTotalProfitNegative;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItemsWithoutCost))]
    private string? _itemsWithoutCostNote;

    [ObservableProperty]
    private bool _hasTaxSummary;

    [ObservableProperty]
    private string _totalTaxText = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private SaleDetailViewModel? _selectedDetail;

    [ObservableProperty]
    private bool _isConfirmActionOpen;

    [ObservableProperty]
    private string _confirmActionTitle = string.Empty;

    [ObservableProperty]
    private string _confirmActionMessage = string.Empty;

    [ObservableProperty]
    private string _confirmActionButtonText = "Confirmar";

    [ObservableProperty]
    private bool _isReturnQuantityVisible;

    [ObservableProperty]
    private string _returnQuantityLabel = "Cantidad a devolver";

    [ObservableProperty]
    private string _returnQuantityText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfirmActionError))]
    private string? _confirmActionError;

    public SalesReportViewModel(
        GetSalesReportHandler handler,
        CancelSaleHandler cancelSale,
        IToastService toast,
        GetUsersHandler? getUsers = null)
    {
        _handler = handler;
        _cancelSale = cancelSale;
        _toast = toast;
        _getUsers = getUsers;
    }

    public override string ModuleKey => "reports-sales";

    public override string Title => "Ventas";

    public override string Subtitle => "Historial de tickets cobrados, importes, impuestos y detalle de productos vendidos.";

    public override string IconData => AppIcons.Reports;

    public override string StatusLabel => "Activo";

    public ObservableCollection<SaleReportItemViewModel> Sales { get; } = [];

    public ObservableCollection<UserFilterOption> UserFilterOptions { get; } = [AllUsersOption];

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public bool HasSales => Sales.Count > 0;

    public bool IsEmpty => !IsLoading && Sales.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

    public bool IsDetailOpen => SelectedDetail is not null;

    public bool HasConfirmActionError => !string.IsNullOrWhiteSpace(ConfirmActionError);

    public string FolioHeader => FormatHeader("Folio", "folio");

    public string DateHeader => FormatHeader("Fecha y hora", "date");

    public string CustomerHeader => FormatHeader("Cliente", "customer");

    public string UserHeader => FormatHeader("Usuario", "user");

    public string SubtotalHeader => FormatHeader("Subtotal", "subtotal");

    public string TaxHeader => FormatHeader("IVA", "tax");

    public string DiscountHeader => FormatHeader("Descuento", "discount");

    public string TotalHeader => FormatHeader("Total", "total");

    public override void OnNavigatedTo()
    {
        _ = RefreshAllAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnSelectedUserFilterChanged(UserFilterOption? value)
    {
        if (!_suppressFilterReload)
        {
            _ = LoadAsync();
        }
    }

    partial void OnCustomFromDateChanged(DateTime? value)
    {
        if (IsCustomSelected)
        {
            _ = LoadAsync();
        }
    }

    partial void OnCustomToDateChanged(DateTime? value)
    {
        if (IsCustomSelected)
        {
            _ = LoadAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        DatePreset = preset;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void SortBy(string column)
    {
        if (SortColumn == column)
        {
            IsSortAscending = !IsSortAscending;
        }
        else
        {
            SortColumn = column;
            IsSortAscending = true;
        }

        ApplySort();
    }

    [RelayCommand]
    private void CloseDetail()
    {
        SelectedDetail = null;
        CancelConfirmAction();
    }

    [RelayCommand]
    private void RequestCancelTicket()
    {
        if (SelectedDetail is null || SelectedDetail.IsCancelled)
        {
            return;
        }

        _pendingActionSaleId = SelectedDetail.Dto.Id;
        _pendingReturnItemId = null;
        _pendingReturnMaxQuantity = 0m;
        _pendingActionLabel = SelectedDetail.Dto.FolioDisplay;
        ConfirmActionTitle = $"¿Cancelar ticket {SelectedDetail.Dto.FolioDisplay}?";
        ConfirmActionMessage = "Se marcará el ticket como cancelado y las existencias de todos los productos aún activos volverán al inventario.";
        ConfirmActionButtonText = "Cancelar ticket";
        IsReturnQuantityVisible = false;
        ReturnQuantityText = string.Empty;
        ConfirmActionError = null;
        IsConfirmActionOpen = true;
    }

    private void RequestReturnItem(SaleDetailLineViewModel line)
    {
        if (SelectedDetail is null || SelectedDetail.IsCancelled || line.IsReturned)
        {
            return;
        }

        _pendingActionSaleId = SelectedDetail.Dto.Id;
        _pendingReturnItemId = line.Id;
        _pendingReturnMaxQuantity = line.ActiveQuantity;
        _pendingReturnUnitSymbol = line.UnitSymbol;
        _pendingActionLabel = line.ProductName;
        ConfirmActionTitle = $"Devolver \"{line.ProductName}\"";
        ConfirmActionMessage = $"Disponibles en este ticket: {line.ActiveQuantityText}. Puedes devolver la cantidad completa o una parte (entera o fraccionaria).";
        ConfirmActionButtonText = "Devolver producto";
        ReturnQuantityLabel = $"Cantidad a devolver ({line.UnitSymbol})";
        ReturnQuantityText = line.ActiveQuantity.ToString("0.####", CultureInfo.InvariantCulture);
        ConfirmActionError = null;
        IsReturnQuantityVisible = true;
        IsConfirmActionOpen = true;
    }

    [RelayCommand]
    private void CancelConfirmAction()
    {
        IsConfirmActionOpen = false;
        IsReturnQuantityVisible = false;
        ConfirmActionError = null;
        ReturnQuantityText = string.Empty;
        _pendingActionSaleId = null;
        _pendingReturnItemId = null;
        _pendingReturnMaxQuantity = 0m;
        _pendingActionLabel = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmReturnOrCancelAsync()
    {
        if (!_pendingActionSaleId.HasValue)
        {
            return;
        }

        var saleId = _pendingActionSaleId.Value;
        var itemId = _pendingReturnItemId;
        var maxQty = _pendingReturnMaxQuantity;
        var unitSymbol = _pendingReturnUnitSymbol;
        var label = _pendingActionLabel;

        decimal? parsedReturnQty = null;
        if (itemId.HasValue)
        {
            var normalized = (ReturnQuantityText ?? string.Empty).Trim().Replace(',', '.');
            if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty <= 0m)
            {
                ConfirmActionError = "Ingresa una cantidad válida mayor a cero.";
                return;
            }

            if (qty > maxQty)
            {
                ConfirmActionError = $"No puedes devolver más de {maxQty.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}.";
                return;
            }

            parsedReturnQty = qty;
        }

        CancelConfirmAction();

        if (itemId.HasValue)
        {
            var result = await _cancelSale.ReturnItemAsync(saleId, itemId.Value, parsedReturnQty);
            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            await LoadAsync();
            await OpenDetailAsync(saleId);
            var qtyNote = $"{parsedReturnQty!.Value.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
            _toast.ShowSuccess(result.Value
                ? $"Se devolvió {qtyNote} de \"{label}\". El ticket quedó cancelado y el stock fue restaurado."
                : $"Se devolvió {qtyNote} de \"{label}\" y se restauró el stock.");
        }
        else
        {
            var result = await _cancelSale.CancelTicketAsync(saleId);
            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            await LoadAsync();
            await OpenDetailAsync(saleId);
            _toast.ShowSuccess($"Ticket {label} cancelado y stock restaurado.");
        }
    }

    private async Task DebouncedLoadAsync()
    {
        var version = ++_loadVersion;
        await Task.Delay(180);
        if (version != _loadVersion)
        {
            return;
        }

        await LoadAsync();
    }

    private async Task RefreshAllAsync()
    {
        await LoadUserFilterOptionsAsync();
        await LoadAsync();
    }

    private async Task LoadUserFilterOptionsAsync()
    {
        if (_getUsers is null)
        {
            return;
        }

        var users = await _getUsers.GetFilterOptionsAsync();
        var previousSelectedId = SelectedUserFilter?.Id;

        _suppressFilterReload = true;
        try
        {
            UserFilterOptions.Clear();
            UserFilterOptions.Add(AllUsersOption);
            foreach (var u in users)
            {
                var label = u.IsActive ? u.FullName : $"{u.FullName} (Inactivo)";
                UserFilterOptions.Add(new UserFilterOption(u.Id, label));
            }

            SelectedUserFilter = previousSelectedId.HasValue
                ? UserFilterOptions.FirstOrDefault(o => o.Id == previousSelectedId.Value) ?? AllUsersOption
                : AllUsersOption;
        }
        finally
        {
            _suppressFilterReload = false;
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var (fromUtc, toUtc) = ResolveDateRange(DatePreset, CustomFromDate, CustomToDate);
            var report = await _handler.HandleAsync(new SalesReportFilter(SearchText, fromUtc, toUtc, SelectedUserFilter?.Id));
            if (version != _loadVersion)
            {
                return;
            }

            _loadedRows = report.Rows.ToList();
            ApplySort();

            var summary = report.Summary;
            SalesCount = summary.ActiveTicketsCount;
            TotalSalesText = $"${summary.TotalSold.ToString("N2", CultureInfo.InvariantCulture)}";
            IsTotalProfitNegative = summary.TotalProfit < 0m;
            TotalProfitText = FormatSignedCurrency(summary.TotalProfit);
            ItemsWithoutCostNote = summary.ItemsWithoutCostCount switch
            {
                0 => null,
                1 => "(1 artículo sin costo)",
                _ => $"({summary.ItemsWithoutCostCount} artículos sin costo)",
            };

            HasTaxSummary = summary.TaxTotal > 0m;
            TotalTaxText = $"${summary.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

            OnPropertyChanged(nameof(HasSales));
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

    private void ApplySort()
    {
        IEnumerable<SaleReportRowDto> ordered = SortColumn switch
        {
            "folio" => IsSortAscending
                ? _loadedRows.OrderBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.Folio),
            "customer" => IsSortAscending
                ? _loadedRows.OrderBy(r => string.IsNullOrWhiteSpace(r.CustomerName) ? "Público en general" : r.CustomerName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => string.IsNullOrWhiteSpace(r.CustomerName) ? "Público en general" : r.CustomerName, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(r => r.Folio),
            "user" => IsSortAscending
                ? _loadedRows.OrderBy(r => string.IsNullOrWhiteSpace(r.UserName) ? "—" : r.UserName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => string.IsNullOrWhiteSpace(r.UserName) ? "—" : r.UserName, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(r => r.Folio),
            "subtotal" => IsSortAscending
                ? _loadedRows.OrderBy(r => r.Subtotal).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.Subtotal).ThenByDescending(r => r.Folio),
            "tax" => IsSortAscending
                ? _loadedRows.OrderBy(r => r.TaxTotal).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.TaxTotal).ThenByDescending(r => r.Folio),
            "discount" => IsSortAscending
                ? _loadedRows.OrderBy(r => r.DiscountTotal).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.DiscountTotal).ThenByDescending(r => r.Folio),
            "total" => IsSortAscending
                ? _loadedRows.OrderBy(r => r.Total).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.Total).ThenByDescending(r => r.Folio),
            _ => IsSortAscending
                ? _loadedRows.OrderBy(r => r.SoldAtUtc).ThenBy(r => r.Folio)
                : _loadedRows.OrderByDescending(r => r.SoldAtUtc).ThenByDescending(r => r.Folio),
        };

        Sales.Clear();
        foreach (var row in ordered)
        {
            Sales.Add(new SaleReportItemViewModel(row, OpenDetailAsync));
        }
    }

    public static string FormatSignedCurrency(decimal value)
        => value < 0m
            ? $"-${Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture)}"
            : $"${value.ToString("N2", CultureInfo.InvariantCulture)}";

    private string FormatHeader(string label, string columnKey) =>
        SortColumn == columnKey
            ? $"{label} {(IsSortAscending ? "▲" : "▼")}"
            : label;

    private async Task OpenDetailAsync(Guid saleId)
    {
        var detail = await _handler.GetDetailAsync(saleId);
        if (detail is not null)
        {
            SelectedDetail = new SaleDetailViewModel(detail, RequestReturnItem);
        }
    }

    private static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolveDateRange(
        string preset,
        DateTime? customFromDate,
        DateTime? customToDate)
    {
        var localNow = DateTimeOffset.Now;
        var todayStartLocal = new DateTimeOffset(localNow.Year, localNow.Month, localNow.Day, 0, 0, 0, localNow.Offset);

        return preset switch
        {
            "today" => (todayStartLocal.ToUniversalTime(), null),
            "week" => (todayStartLocal.AddDays(-6).ToUniversalTime(), null),
            "month" => (new DateTimeOffset(localNow.Year, localNow.Month, 1, 0, 0, 0, localNow.Offset).ToUniversalTime(), null),
            "custom" => ResolveCustomDateRange(customFromDate, customToDate, localNow.Offset),
            _ => (null, null),
        };
    }

    private static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolveCustomDateRange(
        DateTime? fromDate,
        DateTime? toDate,
        TimeSpan localOffset)
    {
        DateTimeOffset? fromUtc = fromDate.HasValue
            ? new DateTimeOffset(fromDate.Value.Year, fromDate.Value.Month, fromDate.Value.Day, 0, 0, 0, localOffset).ToUniversalTime()
            : null;

        DateTimeOffset? toUtc = toDate.HasValue
            ? new DateTimeOffset(toDate.Value.Year, toDate.Value.Month, toDate.Value.Day, 0, 0, 0, localOffset).AddDays(1).AddTicks(-1).ToUniversalTime()
            : null;

        return (fromUtc, toUtc);
    }
}

public sealed class SaleReportItemViewModel
{
    public SaleReportItemViewModel(SaleReportRowDto dto, Func<Guid, Task> onViewDetail)
    {
        Dto = dto;
        ViewDetailCommand = new AsyncRelayCommand(() => onViewDetail(Dto.Id));
    }

    public SaleReportRowDto Dto { get; }

    public string FolioDisplay => Dto.FolioDisplay;

    public bool IsCancelled => Dto.Status == SaleStatus.Cancelled;

    public string DateTimeDisplay => Dto.SoldAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string CustomerDisplay => string.IsNullOrWhiteSpace(Dto.CustomerName)
        ? "Público en general"
        : Dto.CustomerName;

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string SubtotalText => $"${Dto.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxText => $"${Dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string DiscountText => Dto.DiscountTotal > 0m
        ? $"-${Dto.DiscountTotal.ToString("N2", CultureInfo.InvariantCulture)}"
        : "$0.00";

    public string TotalText => $"${Dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public string PaymentMethodDisplay => Dto.PaymentMethod switch
    {
        PaymentMethod.Card => "Tarjeta",
        PaymentMethod.Transfer => "Transferencia",
        PaymentMethod.Mixed => "Mixto",
        _ => "Efectivo",
    };

    public IRelayCommand ViewDetailCommand { get; }
}

public sealed class SaleDetailViewModel
{
    public SaleDetailViewModel(SaleDetailDto dto, Action<SaleDetailLineViewModel> onReturnItem)
    {
        Dto = dto;
        var isCancelled = dto.Status == SaleStatus.Cancelled;
        Items = dto.Items.Select(i => new SaleDetailLineViewModel(i, isCancelled, onReturnItem)).ToList();
    }

    public SaleDetailDto Dto { get; }

    public bool IsCancelled => Dto.Status == SaleStatus.Cancelled;

    public bool CanCancel => !IsCancelled;

    public string Title => $"Ticket {Dto.FolioDisplay}";

    public string DateTimeDisplay => Dto.SoldAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public string CustomerDisplay => string.IsNullOrWhiteSpace(Dto.CustomerName)
        ? "Público en general"
        : Dto.CustomerName;

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string SubtotalText => $"${Dto.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxText => $"${Dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string DiscountText => Dto.DiscountTotal > 0m
        ? $"-${Dto.DiscountTotal.ToString("N2", CultureInfo.InvariantCulture)}"
        : "$0.00";

    public string TotalText => $"${Dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public string CashText => $"${Dto.CashAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string CardText => $"${Dto.CardAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TransferText => $"${Dto.TransferAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string ChangeText => $"${Dto.ChangeAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public bool HasRefundedAmount => Dto.RefundedAmount > 0m;

    public string RefundedText => $"-${Dto.RefundedAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public bool IsProfitNegative => Dto.TotalProfit is < 0m;

    public string ProfitText => Dto.TotalProfit.HasValue
        ? SalesReportViewModel.FormatSignedCurrency(Dto.TotalProfit.Value)
        : "—";

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string? Notes => Dto.Notes;

    public IReadOnlyList<SaleDetailLineViewModel> Items { get; }
}

public sealed class SaleDetailLineViewModel
{
    public SaleDetailLineViewModel(
        SaleDetailItemDto dto,
        bool isTicketCancelled,
        Action<SaleDetailLineViewModel> onReturnItem)
    {
        Id = dto.Id;
        ProductName = dto.ProductName;
        UnitSymbol = dto.UnitSymbol;
        ActiveQuantity = dto.ActiveQuantity;
        ReturnedQuantity = dto.ReturnedQuantity;

        var showActiveAmounts = !isTicketCancelled && dto.ReturnedQuantity > 0m;
        decimal displayQuantity;
        decimal displayDiscount;
        decimal displayTax;
        decimal displayLineTotal;

        if (showActiveAmounts)
        {
            if (dto.ActiveQuantity > 0m)
            {
                var activeAmounts = SalePricingCalculator.CalculateLine(
                    dto.ActiveQuantity,
                    dto.UnitPrice,
                    dto.DiscountPercent,
                    dto.TaxRate);
                displayQuantity = dto.ActiveQuantity;
                displayDiscount = activeAmounts.DiscountAmount;
                displayTax = activeAmounts.TaxAmount;
                displayLineTotal = activeAmounts.LineTotal;
            }
            else
            {
                displayQuantity = 0m;
                displayDiscount = 0m;
                displayTax = 0m;
                displayLineTotal = 0m;
            }
        }
        else
        {
            displayQuantity = dto.Quantity;
            displayDiscount = dto.DiscountAmount;
            displayTax = dto.TaxAmount;
            displayLineTotal = dto.LineTotal;
        }

        QuantityText = $"{displayQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        ActiveQuantityText = $"{dto.ActiveQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        PartialReturnBadgeText = showActiveAmounts && !dto.IsReturned
            ? $"Orig: {dto.Quantity.ToString("0.####", CultureInfo.InvariantCulture)} · Dev: {dto.ReturnedQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}"
            : null;
        UnitPriceText = $"${dto.UnitPrice.ToString("N2", CultureInfo.InvariantCulture)}";
        DiscountText = displayDiscount > 0m
            ? $"-${displayDiscount.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        TaxText = displayTax > 0m
            ? $"${displayTax.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        LineTotalText = $"${displayLineTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        IsReturned = dto.IsReturned;
        HasPartialReturn = showActiveAmounts && !dto.IsReturned;
        CanReturn = !dto.IsReturned && dto.ActiveQuantity > 0m && !isTicketCancelled;
        ReturnCommand = new RelayCommand(() => onReturnItem(this));
    }

    public Guid Id { get; }

    public string ProductName { get; }

    public string UnitSymbol { get; }

    public decimal ActiveQuantity { get; }

    public decimal ReturnedQuantity { get; }

    public string QuantityText { get; }

    public string ActiveQuantityText { get; }

    public bool HasPartialReturn { get; }

    public string? PartialReturnBadgeText { get; }

    public string UnitPriceText { get; }

    public string DiscountText { get; }

    public string TaxText { get; }

    public string LineTotalText { get; }

    public bool IsReturned { get; }

    public bool CanReturn { get; }

    public IRelayCommand ReturnCommand { get; }
}
