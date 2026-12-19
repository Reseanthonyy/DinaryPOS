using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Infrastructure.Printing;

public sealed class TicketPrinterService : ITicketPrinterService
{
    private readonly IReceiptFormatter _formatter;
    private readonly IRawPrinterTransport _transport;

    public TicketPrinterService(
        IReceiptFormatter formatter,
        IRawPrinterTransport transport)
    {
        _formatter = formatter;
        _transport = transport;
    }

    public async Task<Result> PrintDirectAsync(
        ReceiptDocument document,
        PrintingPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(preferences);

        if (string.IsNullOrWhiteSpace(preferences.PrinterName))
        {
            return Result.Failure(DomainError.Validation(
                "Printing.NoPrinterSelected",
                "No hay ninguna impresora térmica configurada en Configuración > Impresión."));
        }

        try
        {
            var formatted = _formatter.Format(document, preferences.PaperWidth, preferences.AutoCut);
            await _transport.SendRawAsync(
                preferences.PrinterName,
                formatted.EscPosBytes,
                document.DocumentTitle,
                cancellationToken);

            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return Result.Failure(DomainError.Validation("Printing.SendFailed", ex.Message));
        }
    }
}
