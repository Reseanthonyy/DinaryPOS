using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Abstractions.Printing;

public sealed record ReceiptFormattedOutput(
    string PlainTextPreview,
    byte[] EscPosBytes);

public interface IReceiptFormatter
{
    ReceiptFormattedOutput Format(
        ReceiptDocument document,
        TicketPaperWidth paperWidth,
        bool autoCut);
}
