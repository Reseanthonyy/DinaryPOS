namespace DinaryPOS.Application.Abstractions.Printing;

public interface IRawPrinterTransport
{
    Task SendRawAsync(
        string printerName,
        byte[] payload,
        string documentName,
        CancellationToken cancellationToken = default);
}
