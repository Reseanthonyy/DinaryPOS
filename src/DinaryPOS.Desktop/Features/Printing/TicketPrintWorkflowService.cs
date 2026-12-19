using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.Printing;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Printing;

public sealed class TicketPrintWorkflowService : ITicketPrintWorkflowService
{
    private readonly BuildReceiptDocumentsHandler _buildDocuments;
    private readonly ITicketPrinterService _printerService;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly IToastService _toast;

    public TicketPrintWorkflowService(
        BuildReceiptDocumentsHandler buildDocuments,
        ITicketPrinterService printerService,
        IUserPreferencesStorage preferencesStorage,
        TicketPreviewViewModel previewModal,
        IToastService toast)
    {
        _buildDocuments = buildDocuments;
        _printerService = printerService;
        _preferencesStorage = preferencesStorage;
        PreviewModal = previewModal;
        _toast = toast;
    }

    public TicketPreviewViewModel PreviewModal { get; }

    public async Task PrintOrPreviewSaleAsync(
        Guid saleId,
        bool isReprint = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var document = await _buildDocuments.BuildSaleReceiptAsync(saleId, isReprint, cancellationToken);
            if (document is null)
            {
                _toast.ShowError("No se encontró la venta para generar el ticket.");
                return;
            }

            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar el ticket: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewSaleAsync(
        SaleDetailDto detail,
        bool isReprint = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detail);

        try
        {
            var document = await _buildDocuments.BuildSaleReceiptAsync(detail, isReprint, cancellationToken);
            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar el ticket: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewQuotationAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var document = await _buildDocuments.BuildQuotationReceiptAsync(quotationId, cancellationToken);
            if (document is null)
            {
                _toast.ShowError("No se encontró la cotización para generar el ticket.");
                return;
            }

            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar la cotización: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewQuotationAsync(
        QuotationDetailDto detail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detail);

        try
        {
            var document = await _buildDocuments.BuildQuotationReceiptAsync(detail, cancellationToken);
            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar la cotización: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewCashCutAsync(
        CashRegisterCutDetailDto cutDetail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cutDetail);

        try
        {
            var document = await _buildDocuments.BuildCashCutReceiptAsync(cutDetail, cancellationToken);
            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar el ticket de corte: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewCashMovementAsync(
        CashRegisterMovementDto movement,
        string shiftFolioDisplay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movement);

        try
        {
            var document = await _buildDocuments.BuildCashMovementReceiptAsync(movement, shiftFolioDisplay, cancellationToken);
            await DispatchAsync(document, overridePreferences: null, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar el comprobante: {ex.Message}");
        }
    }

    public async Task PrintOrPreviewTestAsync(
        PrintingPreferences? overridePreferences = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var prefs = overridePreferences ?? _preferencesStorage.Load().GetPrintingPreferences();
            var document = await _buildDocuments.BuildTestReceiptAsync(prefs, cancellationToken);
            await DispatchAsync(document, prefs, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            _toast.ShowError($"No se pudo preparar el ticket de prueba: {ex.Message}");
        }
    }

    private async Task DispatchAsync(
        ReceiptDocument document,
        PrintingPreferences? overridePreferences,
        CancellationToken cancellationToken)
    {
        var prefs = overridePreferences ?? _preferencesStorage.Load().GetPrintingPreferences();

        if (prefs.OutputMode == TicketOutputMode.DirectPrinter)
        {
            if (string.IsNullOrWhiteSpace(prefs.PrinterName))
            {
                PreviewModal.Open(
                    document,
                    prefs,
                    noticeMessage: "No hay impresora térmica seleccionada. Se abrió la vista previa para que puedas guardarlo en PDF o configurar tu impresora.",
                    isNoticeError: false);
                return;
            }

            var result = await _printerService.PrintDirectAsync(document, prefs, cancellationToken);
            if (result.IsFailure)
            {
                _toast.ShowError($"No se pudo imprimir el ticket: {result.Error.Message}");
                return;
            }

            _toast.ShowSuccess($"Ticket enviado a \"{prefs.PrinterName}\".");
            return;
        }

        PreviewModal.Open(document, prefs);
    }
}
