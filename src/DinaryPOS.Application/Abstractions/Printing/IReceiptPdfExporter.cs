using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Abstractions.Printing;

public interface IReceiptPdfExporter
{
    Task ExportAsync(
        ReceiptDocument document,
        TicketPaperWidth paperWidth,
        string outputFilePath,
        CancellationToken cancellationToken = default);
}
