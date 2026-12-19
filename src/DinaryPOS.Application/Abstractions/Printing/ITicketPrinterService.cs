using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Printing;

public interface ITicketPrinterService
{
    Task<Result> PrintDirectAsync(
        ReceiptDocument document,
        PrintingPreferences preferences,
        CancellationToken cancellationToken = default);
}
