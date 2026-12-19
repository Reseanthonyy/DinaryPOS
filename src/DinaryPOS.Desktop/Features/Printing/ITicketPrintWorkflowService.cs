using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;

namespace DinaryPOS.Desktop.Features.Printing;

public interface ITicketPrintWorkflowService
{
    TicketPreviewViewModel PreviewModal { get; }

    Task PrintOrPreviewSaleAsync(Guid saleId, bool isReprint = false, CancellationToken cancellationToken = default);

    Task PrintOrPreviewSaleAsync(SaleDetailDto detail, bool isReprint = false, CancellationToken cancellationToken = default);

    Task PrintOrPreviewQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default);

    Task PrintOrPreviewQuotationAsync(QuotationDetailDto detail, CancellationToken cancellationToken = default);

    Task PrintOrPreviewCashCutAsync(CashRegisterCutDetailDto cutDetail, CancellationToken cancellationToken = default);

    Task PrintOrPreviewCashMovementAsync(
        CashRegisterMovementDto movement,
        string shiftFolioDisplay,
        CancellationToken cancellationToken = default);

    Task PrintOrPreviewTestAsync(
        PrintingPreferences? overridePreferences = null,
        CancellationToken cancellationToken = default);
}
