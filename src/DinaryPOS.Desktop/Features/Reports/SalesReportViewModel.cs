using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.Printing;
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
    private readonly GetUsersHandler? _getUsers;
    private readonly TimeProvider _timeProvider;
    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private bool _suppressFilterReload;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private UserFilterOption? _selectedUserFilter = AllUsersOption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsYearSelected))]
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

    public SalesReportViewModel(
        GetSalesReportHandler handler,
        GetSaleDetailHandler getSaleDetail,
        CancelSaleHandler cancelSale,
        ReturnSaleItemHandler returnSaleItem,
        IToastService toast,
        GetUsersHandler? getUsers = null,
        TimeProvider? timeProvider = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null)
    {
        _handler = handler;
        _getUsers = getUsers;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize: 25);
        DetailModal = new SaleDetailModalViewModel(
            getSaleDetail,
            cancelSale,
            returnSaleItem,
            toast,
            onMutatedAsync: _ => LoadAsync(),
            ticketPrintWorkflow: ticketPrintWorkflow);
        DetailModal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SaleDetailModalViewModel.SelectedDetail)
                or nameof(SaleDetailModalViewModel.IsDetailOpen)
                or nameof(SaleDetailModalViewModel.IsConfirmActionOpen))
            {
                OnPropertyChanged(e.PropertyName);
            }
        };
    }

    public PaginationStateViewModel Pagination { get; }

    public SaleDetailModalViewModel DetailModal { get; }

    public SaleDetailViewModel? SelectedDetail => DetailModal.SelectedDetail;

    public bool IsDetailOpen => DetailModal.IsDetailOpen;

    public bool IsConfirmActionOpen => DetailModal.IsConfirmActionOpen;

    public IAsyncRelayCommand ConfirmReturnOrCancelCommand => DetailModal.ConfirmReturnOrCancelCommand;

    public override string ModuleKey => "reports-sales";

    public override string Title => "Ventas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;

    public override string StatusLabel => "Activo";

    public ObservableCollection<SaleReportItemViewModel> Sales { get; } = [];

    public ObservableCollection<UserFilterOption> UserFilterOptions { get; } = [AllUsersOption];

    public bool IsTodaySelected => DatePreset == "today";

    public bool IsWeekSelected => DatePreset == "week";

    public bool IsMonthSelected => DatePreset == "month";

    public bool IsYearSelected => DatePreset == "year";

    public bool IsAllSelected => DatePreset == "all";

    public bool IsCustomSelected => DatePreset == "custom";

    public bool HasSales => Sales.Count > 0;

    public bool IsEmpty => !IsLoading && Sales.Count == 0;

    public bool HasItemsWithoutCost => !string.IsNullOrWhiteSpace(ItemsWithoutCostNote);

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
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnSelectedUserFilterChanged(UserFilterOption? value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = LoadAsync();
        }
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

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        DatePreset = preset;
        Pagination.ResetToFirstPage();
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

        Pagination.ResetToFirstPage();
        _ = LoadAsync();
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

    public async Task RefreshAllAsync()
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
            var (fromUtc, toUtc) = ReportDateRangeHelper.Resolve(_timeProvider.GetLocalNow(), DatePreset, CustomFromDate, CustomToDate);
            var pageRequest = Pagination.ToPageRequest(
                SortColumn,
                IsSortAscending ? SortDirection.Ascending : SortDirection.Descending);

            var report = await _handler.HandleAsync(
                new SalesReportFilter(SearchText, fromUtc, toUtc, SelectedUserFilter?.Id),
                pageRequest,
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            Sales.Clear();
            foreach (var row in report.Rows)
            {
                Sales.Add(new SaleReportItemViewModel(row, OpenDetailAsync));
            }

            Pagination.UpdateTotals(report.TotalCount, report.PageNumber);

            var summary = report.Summary;
            SalesCount = summary.ActiveTicketsCount;
            TotalSalesText = $"${summary.TotalSold.ToString("N2", CultureInfo.InvariantCulture)}";
            IsTotalProfitNegative = summary.TotalProfit < 0m;
            TotalProfitText = CurrencyFormatting.FormatSignedCurrency(summary.TotalProfit);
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

    public static string FormatSignedCurrency(decimal value)
        => CurrencyFormatting.FormatSignedCurrency(value);

    private string FormatHeader(string label, string columnKey) =>
        SortColumn == columnKey
            ? $"{label} {(IsSortAscending ? "▲" : "▼")}"
            : label;

    private Task OpenDetailAsync(Guid saleId)
        => DetailModal.OpenAsync(saleId);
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
        ? CurrencyFormatting.FormatSignedCurrency(Dto.TotalProfit.Value)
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
