using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Reports;

/// <summary>
/// Reusable ticket detail modal state supporting partial/full returns and ticket cancellation.
/// </summary>
public sealed partial class SaleDetailModalViewModel : ObservableObject
{
    private readonly GetSaleDetailHandler? _getSaleDetail;
    private readonly CancelSaleHandler? _cancelSale;
    private readonly ReturnSaleItemHandler? _returnSaleItem;
    private readonly IToastService _toast;
    private readonly Func<Guid, Task>? _onMutatedAsync;
    private readonly ITicketPrintWorkflowService? _ticketPrintWorkflow;

    private Guid? _pendingActionSaleId;
    private Guid? _pendingReturnItemId;
    private decimal _pendingReturnMaxQuantity;
    private string _pendingReturnUnitSymbol = "pz";
    private string _pendingActionLabel = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    [NotifyPropertyChangedFor(nameof(CanPrintTicket))]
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

    public SaleDetailModalViewModel(
        GetSaleDetailHandler? getSaleDetail,
        CancelSaleHandler? cancelSale,
        ReturnSaleItemHandler? returnSaleItem,
        IToastService toast,
        Func<Guid, Task>? onMutatedAsync = null,
        ITicketPrintWorkflowService? ticketPrintWorkflow = null)
    {
        _getSaleDetail = getSaleDetail;
        _cancelSale = cancelSale;
        _returnSaleItem = returnSaleItem;
        _toast = toast;
        _onMutatedAsync = onMutatedAsync;
        _ticketPrintWorkflow = ticketPrintWorkflow;
    }

    public bool IsDetailOpen => SelectedDetail is not null;

    public bool CanPrintTicket => _ticketPrintWorkflow is not null && SelectedDetail is not null;

    public bool HasConfirmActionError => !string.IsNullOrWhiteSpace(ConfirmActionError);

    public async Task OpenAsync(Guid saleId)
    {
        if (_getSaleDetail is null)
        {
            _toast.ShowError("No se encontró el detalle del ticket seleccionado.");
            return;
        }

        var detail = await _getSaleDetail.HandleAsync(saleId);
        if (detail is null)
        {
            _toast.ShowError("No se encontró el detalle del ticket seleccionado.");
            return;
        }

        SelectedDetail = new SaleDetailViewModel(detail, RequestReturnItem);
    }

    [RelayCommand]
    public void CloseDetail()
    {
        SelectedDetail = null;
        CancelConfirmAction();
    }

    [RelayCommand]
    private async Task PrintTicketAsync()
    {
        if (SelectedDetail is null || _ticketPrintWorkflow is null)
        {
            return;
        }

        await _ticketPrintWorkflow.PrintOrPreviewSaleAsync(SelectedDetail.Dto, isReprint: true);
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
            if (_returnSaleItem is null)
            {
                _toast.ShowError("No es posible procesar devoluciones desde esta vista.");
                return;
            }

            var result = await _returnSaleItem.HandleAsync(saleId, itemId.Value, parsedReturnQty);
            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            if (_onMutatedAsync is not null)
            {
                await _onMutatedAsync(saleId);
            }

            await OpenAsync(saleId);
            var qtyNote = $"{parsedReturnQty!.Value.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
            _toast.ShowSuccess(result.Value
                ? $"Se devolvió {qtyNote} de \"{label}\". El ticket quedó cancelado y el stock fue restaurado."
                : $"Se devolvió {qtyNote} de \"{label}\" y se restauró el stock.");
        }
        else
        {
            if (_cancelSale is null)
            {
                _toast.ShowError("No es posible cancelar tickets desde esta vista.");
                return;
            }

            var result = await _cancelSale.CancelTicketAsync(saleId);
            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            if (_onMutatedAsync is not null)
            {
                await _onMutatedAsync(saleId);
            }

            await OpenAsync(saleId);
            _toast.ShowSuccess($"Ticket {label} cancelado y stock restaurado.");
        }
    }
}
