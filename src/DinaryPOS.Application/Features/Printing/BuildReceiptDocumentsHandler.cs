using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Settings.GetBusinessProfile;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Quotations;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Printing;

public sealed class BuildReceiptDocumentsHandler
{
    private readonly GetBusinessProfileHandler _getBusinessProfile;
    private readonly GetSaleDetailHandler _getSaleDetail;
    private readonly GetQuotationDetailHandler? _getQuotationDetail;
    private readonly TimeProvider _timeProvider;

    public BuildReceiptDocumentsHandler(
        GetBusinessProfileHandler getBusinessProfile,
        GetSaleDetailHandler getSaleDetail,
        TimeProvider? timeProvider = null,
        GetQuotationDetailHandler? getQuotationDetail = null)
    {
        _getBusinessProfile = getBusinessProfile;
        _getSaleDetail = getSaleDetail;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _getQuotationDetail = getQuotationDetail;
    }

    public async Task<SaleReceiptDocument?> BuildSaleReceiptAsync(
        Guid saleId,
        bool isReprint = false,
        CancellationToken cancellationToken = default)
    {
        var detail = await _getSaleDetail.HandleAsync(saleId, cancellationToken);
        if (detail is null)
        {
            return null;
        }

        return await BuildSaleReceiptAsync(detail, isReprint, cancellationToken);
    }

    public async Task<SaleReceiptDocument> BuildSaleReceiptAsync(
        SaleDetailDto detail,
        bool isReprint = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var header = await LoadHeaderAsync(cancellationToken);
        var items = detail.Items
            .Select(item => new SaleReceiptItem(
                Quantity: item.Quantity,
                UnitSymbol: item.UnitSymbol,
                ProductName: item.ProductName,
                UnitPrice: item.UnitPrice,
                DiscountPercent: item.DiscountPercent,
                DiscountAmount: item.DiscountAmount,
                LineTotal: item.LineTotal,
                ReturnedQuantity: item.ReturnedQuantity))
            .ToList();

        return new SaleReceiptDocument(
            Business: header,
            FolioDisplay: detail.FolioDisplay,
            SoldAtUtc: detail.SoldAtUtc,
            CashierName: string.IsNullOrWhiteSpace(detail.UserName) ? "—" : detail.UserName,
            CustomerName: string.IsNullOrWhiteSpace(detail.CustomerName) ? "Público en general" : detail.CustomerName,
            IsReprint: isReprint,
            IsCancelled: detail.Status == SaleStatus.Cancelled,
            Items: items,
            Subtotal: detail.Subtotal,
            DiscountTotal: detail.DiscountTotal,
            TaxTotal: detail.TaxTotal,
            Total: detail.Total,
            CashAmount: detail.CashAmount,
            CardAmount: detail.CardAmount,
            TransferAmount: detail.TransferAmount,
            ChangeAmount: detail.ChangeAmount,
            RefundedAmount: detail.RefundedAmount,
            Notes: detail.Notes);
    }

    public async Task<CashCutReceiptDocument> BuildCashCutReceiptAsync(
        CashRegisterCutDetailDto detail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var header = await LoadHeaderAsync(cancellationToken);
        var rows = new List<CashCutChannelRow>
        {
            ToRow("Fondo inicial", detail.OpeningFund),
            ToRow("Depósitos", detail.Deposits),
            ToRow("Ventas", detail.SettledSales),
            ToRow("Devol./Cancel.", detail.RefundsAndCancellations, isNegative: true),
            ToRow("Retiros", detail.PartialWithdrawals, isNegative: true),
            ToRow("Esperado", detail.ExpectedTotal, isBold: true),
        };

        if (detail.CountedTotal is not null && detail.DifferenceTotal is not null)
        {
            rows.Add(ToRow("Contado", detail.CountedTotal, isBold: true));
            rows.Add(ToRow("Diferencia", detail.DifferenceTotal, isBold: true));
        }

        var deposits = detail.DepositsList
            .Select(m => new CashCutMovementItem(m.OccurredAtUtc, "Depósito", m.Concept, m.Amount))
            .ToList();

        var withdrawals = detail.WithdrawalsList
            .Select(m => new CashCutMovementItem(
                m.OccurredAtUtc,
                FormatWithdrawalReason(m),
                m.Concept,
                m.Amount))
            .ToList();

        var refunds = detail.RefundsList
            .Select(m => new CashCutMovementItem(
                m.OccurredAtUtc,
                m.SaleFolioSnapshot ?? "Devol.",
                m.Concept,
                m.Amount))
            .ToList();

        return new CashCutReceiptDocument(
            Business: header,
            FolioDisplay: detail.FolioDisplay,
            StatusText: detail.Status == CashRegisterShiftStatus.Open ? "Abierto" : "Cerrado",
            CashierName: string.IsNullOrWhiteSpace(detail.UserName) ? "—" : detail.UserName,
            OpenedAtUtc: detail.OpenedAtUtc,
            ClosedAtUtc: detail.ClosedAtUtc,
            Rows: rows,
            Deposits: deposits,
            Withdrawals: withdrawals,
            Refunds: refunds,
            ClosingNotes: detail.ClosingNotes);
    }

    public async Task<CashMovementReceiptDocument> BuildCashMovementReceiptAsync(
        CashRegisterMovementDto movement,
        string shiftFolioDisplay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movement);

        var header = await LoadHeaderAsync(cancellationToken);
        var isDeposit = movement.Type == CashRegisterMovementType.CashDeposit;
        var reasonLabel = isDeposit
            ? "Depósito de efectivo"
            : FormatWithdrawalReason(movement);

        return new CashMovementReceiptDocument(
            Business: header,
            ShiftFolioDisplay: shiftFolioDisplay,
            IsDeposit: isDeposit,
            ReasonLabel: reasonLabel,
            Concept: movement.Concept,
            Amount: movement.Amount,
            CashierName: string.IsNullOrWhiteSpace(movement.UserName) ? "—" : movement.UserName,
            OccurredAtUtc: movement.OccurredAtUtc,
            Notes: movement.Notes,
            ReferenceFolio: movement.PurchaseFolioSnapshot ?? movement.SaleFolioSnapshot);
    }

    public async Task<TestReceiptDocument> BuildTestReceiptAsync(
        PrintingPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var header = await LoadHeaderAsync(cancellationToken);
        return new TestReceiptDocument(
            Business: header,
            GeneratedAtUtc: _timeProvider.GetUtcNow(),
            PaperWidthMm: (int)preferences.PaperWidth,
            PrinterName: preferences.PrinterName,
            AutoCut: preferences.AutoCut);
    }

    public async Task<QuotationReceiptDocument?> BuildQuotationReceiptAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
    {
        if (_getQuotationDetail is null)
        {
            return null;
        }

        var detail = await _getQuotationDetail.HandleAsync(quotationId, cancellationToken);
        if (detail is null)
        {
            return null;
        }

        return await BuildQuotationReceiptAsync(detail, cancellationToken);
    }

    public async Task<QuotationReceiptDocument> BuildQuotationReceiptAsync(
        QuotationDetailDto detail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var header = await LoadHeaderAsync(cancellationToken);
        var items = detail.Items
            .Select(item => new SaleReceiptItem(
                Quantity: item.Quantity,
                UnitSymbol: item.UnitSymbol,
                ProductName: item.ProductName,
                UnitPrice: item.UnitPrice,
                DiscountPercent: item.DiscountPercent,
                DiscountAmount: item.DiscountAmount,
                LineTotal: item.LineTotal))
            .ToList();

        return new QuotationReceiptDocument(
            Business: header,
            FolioDisplay: detail.FolioDisplay,
            CreatedAtUtc: detail.CreatedAtUtc,
            CashierName: string.IsNullOrWhiteSpace(detail.UserName) ? "—" : detail.UserName,
            CustomerName: string.IsNullOrWhiteSpace(detail.CustomerName) ? "Público en general" : detail.CustomerName,
            StatusText: detail.Status == QuotationStatus.Completed ? "Concluida" : "Pendiente",
            ConvertedSaleFolio: detail.ConvertedSaleFolio,
            Items: items,
            Subtotal: detail.Subtotal,
            DiscountTotal: detail.DiscountTotal,
            TaxTotal: detail.TaxTotal,
            Total: detail.Total,
            Notes: detail.Notes);
    }

    private async Task<ReceiptHeaderInfo> LoadHeaderAsync(CancellationToken cancellationToken)
    {
        var profile = await _getBusinessProfile.HandleAsync(cancellationToken);
        return new ReceiptHeaderInfo(
            BusinessName: profile.BusinessName,
            TaxId: profile.TaxId,
            Address: profile.Address,
            Phone: profile.Phone,
            HeaderMessage: profile.TicketHeader,
            FooterMessage: profile.TicketFooter,
            LogoAbsolutePath: profile.LogoAbsolutePath);
    }

    private static CashCutChannelRow ToRow(
        string label,
        CashRegisterChannelTotals totals,
        bool isNegative = false,
        bool isBold = false)
        => new(label, totals.Cash, totals.Card, totals.Transfer, totals.Total, isNegative, isBold);

    private static string FormatWithdrawalReason(CashRegisterMovementDto movement)
        => movement.WithdrawalReason switch
        {
            CashWithdrawalReason.PurchasePayment => !string.IsNullOrWhiteSpace(movement.PurchaseFolioSnapshot)
                ? $"Pago compra {movement.PurchaseFolioSnapshot}"
                : "Pago de compra",
            CashWithdrawalReason.OperatingExpense => !string.IsNullOrWhiteSpace(movement.ExpenseCategoryNameSnapshot)
                ? $"Gasto ({movement.ExpenseCategoryNameSnapshot})"
                : "Gasto operativo",
            _ => "Retiro general",
        };
}
