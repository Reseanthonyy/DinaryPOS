namespace DinaryPOS.Application.Abstractions.Printing;

public sealed record ReceiptHeaderInfo(
    string BusinessName,
    string? TaxId,
    string? Address,
    string? Phone,
    string? HeaderMessage,
    string? FooterMessage,
    string? LogoAbsolutePath);

public enum ReceiptDocumentKind
{
    Sale,
    Quotation,
    CashCut,
    CashMovement,
    Test,
}

public abstract record ReceiptDocument(
    ReceiptDocumentKind Kind,
    string DocumentTitle,
    string SuggestedPdfFileName,
    ReceiptHeaderInfo Business);

public sealed record SaleReceiptItem(
    decimal Quantity,
    string UnitSymbol,
    string ProductName,
    decimal UnitPrice,
    decimal? DiscountPercent,
    decimal DiscountAmount,
    decimal LineTotal,
    decimal ReturnedQuantity = 0m);

public sealed record SaleReceiptDocument(
    ReceiptHeaderInfo Business,
    string FolioDisplay,
    DateTimeOffset SoldAtUtc,
    string CashierName,
    string CustomerName,
    bool IsReprint,
    bool IsCancelled,
    IReadOnlyList<SaleReceiptItem> Items,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal Total,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount,
    decimal ChangeAmount,
    decimal RefundedAmount,
    string? Notes)
    : ReceiptDocument(
        ReceiptDocumentKind.Sale,
        IsReprint ? $"Ticket {FolioDisplay} (Reimpresión)" : $"Ticket {FolioDisplay}",
        $"ticket_{SanitizeFileToken(FolioDisplay)}",
        Business)
{
    internal static string SanitizeFileToken(string value)
        => string.Concat((value ?? string.Empty).Where(char.IsLetterOrDigit)).ToLowerInvariant();
}

public sealed record CashCutChannelRow(
    string Label,
    decimal Cash,
    decimal Card,
    decimal Transfer,
    decimal Total,
    bool IsNegative = false,
    bool IsBold = false);

public sealed record CashCutMovementItem(
    DateTimeOffset OccurredAtUtc,
    string Label,
    string Concept,
    decimal Amount);

public sealed record CashCutReceiptDocument(
    ReceiptHeaderInfo Business,
    string FolioDisplay,
    string StatusText,
    string CashierName,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    IReadOnlyList<CashCutChannelRow> Rows,
    IReadOnlyList<CashCutMovementItem> Deposits,
    IReadOnlyList<CashCutMovementItem> Withdrawals,
    IReadOnlyList<CashCutMovementItem> Refunds,
    string? ClosingNotes)
    : ReceiptDocument(
        ReceiptDocumentKind.CashCut,
        $"Corte de caja {FolioDisplay}",
        $"corte_{SaleReceiptDocument.SanitizeFileToken(FolioDisplay)}",
        Business);

public sealed record CashMovementReceiptDocument(
    ReceiptHeaderInfo Business,
    string ShiftFolioDisplay,
    bool IsDeposit,
    string ReasonLabel,
    string Concept,
    decimal Amount,
    string CashierName,
    DateTimeOffset OccurredAtUtc,
    string? Notes,
    string? ReferenceFolio = null)
    : ReceiptDocument(
        ReceiptDocumentKind.CashMovement,
        IsDeposit ? $"Depósito en caja {ShiftFolioDisplay}" : $"Retiro de caja {ShiftFolioDisplay}",
        $"{(IsDeposit ? "deposito" : "retiro")}_{SaleReceiptDocument.SanitizeFileToken(ShiftFolioDisplay)}_{OccurredAtUtc.ToLocalTime():yyyyMMdd_HHmm}",
        Business);

public sealed record TestReceiptDocument(
    ReceiptHeaderInfo Business,
    DateTimeOffset GeneratedAtUtc,
    int PaperWidthMm,
    string? PrinterName,
    bool AutoCut)
    : ReceiptDocument(
        ReceiptDocumentKind.Test,
        "Ticket de prueba",
        "ticket_prueba",
        Business);

public sealed record QuotationReceiptDocument(
    ReceiptHeaderInfo Business,
    string FolioDisplay,
    DateTimeOffset CreatedAtUtc,
    string CashierName,
    string CustomerName,
    string StatusText,
    string? ConvertedSaleFolio,
    IReadOnlyList<SaleReceiptItem> Items,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal Total,
    string? Notes)
    : ReceiptDocument(
        ReceiptDocumentKind.Quotation,
        $"Cotización {FolioDisplay}",
        $"cotizacion_{SaleReceiptDocument.SanitizeFileToken(FolioDisplay)}",
        Business);
