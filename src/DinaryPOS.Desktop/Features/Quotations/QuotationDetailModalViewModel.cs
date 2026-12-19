using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Desktop.Features.Quotations;

public sealed class QuotationDetailLineViewModel
{
    public QuotationDetailLineViewModel(QuotationDetailItemDto dto)
    {
        QuantityText = $"{dto.Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {dto.UnitSymbol}";
        ProductName = dto.ProductName;
        UnitPriceText = $"${dto.UnitPrice.ToString("N2", CultureInfo.InvariantCulture)}";
        DiscountText = dto.DiscountAmount > 0m
            ? $"-${dto.DiscountAmount.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        TaxText = dto.TaxAmount > 0m
            ? $"${dto.TaxAmount.ToString("N2", CultureInfo.InvariantCulture)}"
            : "—";
        LineTotalText = $"${dto.LineTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        BadgeText = dto.CustomUnitPrice.HasValue
            ? "Precio editado"
            : dto.AppliedWholesale
                ? "Mayoreo"
                : null;
        HasBadge = !string.IsNullOrWhiteSpace(BadgeText);
    }

    public string QuantityText { get; }

    public string ProductName { get; }

    public string UnitPriceText { get; }

    public string DiscountText { get; }

    public string TaxText { get; }

    public string LineTotalText { get; }

    public string? BadgeText { get; }

    public bool HasBadge { get; }
}

public sealed partial class QuotationDetailModalViewModel : ObservableObject
{
    private readonly GetQuotationDetailHandler _getDetail;
    private readonly IToastService _toast;
    private readonly ITicketPrintWorkflowService? _ticketPrintWorkflow;
    private readonly Func<Guid, Task>? _onEditRequested;
    private readonly Func<Guid, Task>? _onChargeRequested;
    private readonly Func<Guid, Task>? _onViewSaleRequested;

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    [NotifyPropertyChangedFor(nameof(IsCompleted))]
    [NotifyPropertyChangedFor(nameof(HasConvertedSale))]
    [NotifyPropertyChangedFor(nameof(CanEditOrCharge))]
    private QuotationDetailDto? _detail;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _dateTimeDisplay = string.Empty;

    [ObservableProperty]
    private string _customerDisplay = "Público en general";

    [ObservableProperty]
    private string _userDisplay = "—";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _convertedSaleFolioDisplay = string.Empty;

    [ObservableProperty]
    private string _subtotalText = "$0.00";

    [ObservableProperty]
    private string _discountTotalText = "$0.00";

    [ObservableProperty]
    private bool _hasDiscount;

    [ObservableProperty]
    private string _taxTotalText = "$0.00";

    [ObservableProperty]
    private bool _hasTax;

    [ObservableProperty]
    private string _totalText = "$0.00";

    public QuotationDetailModalViewModel(
        GetQuotationDetailHandler getDetail,
        IToastService toast,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null,
        Func<Guid, Task>? onEditRequested = null,
        Func<Guid, Task>? onChargeRequested = null,
        Func<Guid, Task>? onViewSaleRequested = null)
    {
        _getDetail = getDetail;
        _toast = toast;
        _ticketPrintWorkflow = ticketPrintWorkflow;
        _onEditRequested = onEditRequested;
        _onChargeRequested = onChargeRequested;
        _onViewSaleRequested = onViewSaleRequested;
    }

    public ObservableCollection<QuotationDetailLineViewModel> Items { get; } = [];

    public bool IsPending => Detail?.Status == QuotationStatus.Pending;

    public bool IsCompleted => Detail?.Status == QuotationStatus.Completed;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public bool HasConvertedSale => Detail?.ConvertedSaleId.HasValue == true && !string.IsNullOrWhiteSpace(Detail.ConvertedSaleFolio);

    public bool CanEditOrCharge => IsPending && _onEditRequested is not null && _onChargeRequested is not null;

    public bool CanPrint => _ticketPrintWorkflow is not null && Detail is not null;

    public async Task OpenAsync(Guid quotationId)
    {
        var dto = await _getDetail.HandleAsync(quotationId);
        if (dto is null)
        {
            _toast.ShowError("No se encontró el detalle de la cotización.");
            return;
        }

        Detail = dto;
        Title = $"Cotización {dto.FolioDisplay}";
        StatusText = dto.Status == QuotationStatus.Completed ? "Concluida" : "Pendiente";
        DateTimeDisplay = (dto.CompletedAtUtc ?? dto.CreatedAtUtc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        CustomerDisplay = string.IsNullOrWhiteSpace(dto.CustomerName) ? "Público en general" : dto.CustomerName;
        UserDisplay = string.IsNullOrWhiteSpace(dto.UserName) ? "—" : dto.UserName;
        Notes = dto.Notes ?? string.Empty;
        ConvertedSaleFolioDisplay = dto.ConvertedSaleFolio ?? string.Empty;
        SubtotalText = $"${dto.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";
        DiscountTotalText = $"-${dto.DiscountTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        HasDiscount = dto.DiscountTotal > 0m;
        TaxTotalText = $"${dto.TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";
        HasTax = dto.TaxTotal > 0m;
        TotalText = $"${dto.Total.ToString("N2", CultureInfo.InvariantCulture)}";

        Items.Clear();
        foreach (var item in dto.Items)
        {
            Items.Add(new QuotationDetailLineViewModel(item));
        }

        OnPropertyChanged(nameof(CanPrint));
        IsOpen = true;
    }

    [RelayCommand]
    public void Close()
    {
        IsOpen = false;
        Detail = null;
        Items.Clear();
    }

    [RelayCommand]
    private async Task PrintQuotationAsync()
    {
        if (Detail is null || _ticketPrintWorkflow is null)
        {
            return;
        }

        await _ticketPrintWorkflow.PrintOrPreviewQuotationAsync(Detail);
    }

    [RelayCommand]
    private async Task EditQuotationAsync()
    {
        if (Detail is null || !IsPending || _onEditRequested is null)
        {
            return;
        }

        var id = Detail.Id;
        Close();
        await _onEditRequested(id);
    }

    [RelayCommand]
    private async Task ChargeQuotationAsync()
    {
        if (Detail is null || !IsPending || _onChargeRequested is null)
        {
            return;
        }

        var id = Detail.Id;
        Close();
        await _onChargeRequested(id);
    }

    [RelayCommand]
    private async Task ViewConvertedSaleAsync()
    {
        if (Detail?.ConvertedSaleId is not { } saleId || _onViewSaleRequested is null)
        {
            return;
        }

        await _onViewSaleRequested(saleId);
    }
}
