using System.Globalization;
using System.Text;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Infrastructure.Printing;

public sealed class EscPosReceiptFormatter : IReceiptFormatter
{
    private static readonly byte[] CmdInit = [0x1B, 0x40];
    private static readonly byte[] CmdCodePagePc850 = [0x1B, 0x74, EscPosEncoding.CodePagePc850];
    private static readonly byte[] CmdAlignLeft = [0x1B, 0x61, 0x00];
    private static readonly byte[] CmdAlignCenter = [0x1B, 0x61, 0x01];
    private static readonly byte[] CmdBoldOn = [0x1B, 0x45, 0x01];
    private static readonly byte[] CmdBoldOff = [0x1B, 0x45, 0x00];
    private static readonly byte[] CmdSizeNormal = [0x1D, 0x21, 0x00];
    private static readonly byte[] CmdSizeDoubleHeight = [0x1D, 0x21, 0x01];
    private static readonly byte[] CmdSizeDouble = [0x1D, 0x21, 0x11];
    private static readonly byte[] CmdPartialCut = [0x1D, 0x56, 0x42, 0x00];

    public ReceiptFormattedOutput Format(
        ReceiptDocument document,
        TicketPaperWidth paperWidth,
        bool autoCut)
    {
        ArgumentNullException.ThrowIfNull(document);

        var cols = paperWidth == TicketPaperWidth.Width58Mm ? 32 : 48;
        var preview = new StringBuilder(1024);
        var bytes = new List<byte>(2048);

        bytes.AddRange(CmdInit);
        bytes.AddRange(CmdCodePagePc850);

        // Optional raster logo on thermal output (preview modal renders the logo natively as an image)
        var logoBytes = EscPosRasterLogoEncoder.Encode(document.Business.LogoAbsolutePath, paperWidth);
        if (logoBytes.Length > 0)
        {
            bytes.AddRange(CmdAlignCenter);
            bytes.AddRange(logoBytes);
            bytes.Add((byte)'\n');
        }

        // Business Header
        WriteCentered(preview, bytes, cols, document.Business.BusinessName, bold: true, doubleSize: true);

        if (!string.IsNullOrWhiteSpace(document.Business.TaxId))
        {
            WriteCentered(preview, bytes, cols, $"RFC: {document.Business.TaxId}");
        }

        if (!string.IsNullOrWhiteSpace(document.Business.Address))
        {
            WriteCentered(preview, bytes, cols, document.Business.Address);
        }

        if (!string.IsNullOrWhiteSpace(document.Business.Phone))
        {
            WriteCentered(preview, bytes, cols, $"Tel: {document.Business.Phone}");
        }

        if (!string.IsNullOrWhiteSpace(document.Business.HeaderMessage))
        {
            WriteCentered(preview, bytes, cols, document.Business.HeaderMessage);
        }

        WriteSeparator(preview, bytes, cols, '=');

        switch (document)
        {
            case SaleReceiptDocument sale:
                FormatSaleBody(preview, bytes, cols, sale);
                break;
            case QuotationReceiptDocument quotation:
                FormatQuotationBody(preview, bytes, cols, quotation);
                break;
            case CashCutReceiptDocument cut:
                FormatCashCutBody(preview, bytes, cols, cut);
                break;
            case CashMovementReceiptDocument movement:
                FormatCashMovementBody(preview, bytes, cols, movement);
                break;
            case TestReceiptDocument test:
                FormatTestBody(preview, bytes, cols, test);
                break;
        }

        // Footer
        if (!string.IsNullOrWhiteSpace(document.Business.FooterMessage))
        {
            WriteSeparator(preview, bytes, cols, '-');
            WriteCentered(preview, bytes, cols, document.Business.FooterMessage);
        }

        // Feed paper cleanly before optional cut
        for (var i = 0; i < 4; i++)
        {
            bytes.Add((byte)'\n');
        }

        if (autoCut)
        {
            bytes.AddRange(CmdPartialCut);
        }

        return new ReceiptFormattedOutput(
            PlainTextPreview: preview.ToString().TrimEnd('\r', '\n'),
            EscPosBytes: [.. bytes]);
    }

    private static void FormatSaleBody(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        SaleReceiptDocument sale)
    {
        if (sale.IsCancelled)
        {
            WriteCentered(preview, bytes, cols, "*** CANCELADO ***", bold: true);
        }

        if (sale.IsReprint)
        {
            WriteCentered(preview, bytes, cols, "*** REIMPRESIÓN ***", bold: true);
        }

        WriteKeyValue(preview, bytes, cols, "Ticket:", sale.FolioDisplay, bold: true);
        WriteKeyValue(preview, bytes, cols, "Fecha:", FormatDateTime(sale.SoldAtUtc));
        WriteKeyValue(preview, bytes, cols, "Atendió:", sale.CashierName);
        WriteKeyValue(preview, bytes, cols, "Cliente:", sale.CustomerName);

        WriteSeparator(preview, bytes, cols, '-');

        // Header line for items
        WritePairLine(preview, bytes, cols, "Cant. Descripción", "Importe", bold: true);
        WriteSeparator(preview, bytes, cols, '-');

        foreach (var item in sale.Items)
        {
            var qtyText = item.Quantity.ToString("0.####", CultureInfo.InvariantCulture);
            var left = $"{qtyText} {item.UnitSymbol} {item.ProductName}";
            var right = FormatMoney(item.LineTotal);
            WriteItemRow(preview, bytes, cols, left, right);

            var detailParts = new List<string>();
            detailParts.Add($"@ {FormatMoney(item.UnitPrice)}");
            if (item.DiscountAmount > 0m)
            {
                var pct = item.DiscountPercent.HasValue
                    ? $"{item.DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}% "
                    : string.Empty;
                detailParts.Add($"Desc. {pct}-{FormatMoney(item.DiscountAmount)}");
            }

            if (item.ReturnedQuantity > 0m)
            {
                detailParts.Add($"Dev: {item.ReturnedQuantity.ToString("0.####", CultureInfo.InvariantCulture)}");
            }

            WriteLeft(preview, bytes, cols, "  " + string.Join(" · ", detailParts));
        }

        WriteSeparator(preview, bytes, cols, '-');

        WritePairLine(preview, bytes, cols, "Subtotal:", FormatMoney(sale.Subtotal));
        if (sale.DiscountTotal > 0m)
        {
            WritePairLine(preview, bytes, cols, "Descuentos:", $"-{FormatMoney(sale.DiscountTotal)}");
        }

        if (sale.TaxTotal > 0m)
        {
            WritePairLine(preview, bytes, cols, "IVA:", FormatMoney(sale.TaxTotal));
        }

        WritePairLine(preview, bytes, cols, "TOTAL:", FormatMoney(sale.Total), bold: true, doubleHeight: true);

        if (sale.RefundedAmount > 0m)
        {
            WritePairLine(preview, bytes, cols, "Devuelto:", $"-{FormatMoney(sale.RefundedAmount)}");
        }

        WriteSeparator(preview, bytes, cols, '-');

        if (sale.CashAmount > 0m)
        {
            WritePairLine(preview, bytes, cols, "Efectivo:", FormatMoney(sale.CashAmount));
        }

        if (sale.CardAmount > 0m)
        {
            WritePairLine(preview, bytes, cols, "Tarjeta:", FormatMoney(sale.CardAmount));
        }

        if (sale.TransferAmount > 0m)
        {
            WritePairLine(preview, bytes, cols, "Transferencia:", FormatMoney(sale.TransferAmount));
        }

        var received = sale.CashAmount + sale.CardAmount + sale.TransferAmount;
        if (received > 0m)
        {
            WritePairLine(preview, bytes, cols, "Recibido:", FormatMoney(received));
        }

        if (sale.ChangeAmount > 0m)
        {
            WritePairLine(preview, bytes, cols, "Cambio:", FormatMoney(sale.ChangeAmount), bold: true);
        }

        if (!string.IsNullOrWhiteSpace(sale.Notes))
        {
            WriteSeparator(preview, bytes, cols, '-');
            WriteLeft(preview, bytes, cols, $"Nota: {sale.Notes}");
        }
    }

    private static void FormatQuotationBody(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        QuotationReceiptDocument quotation)
    {
        WriteCentered(preview, bytes, cols, "*** COTIZACIÓN ***", bold: true);
        WriteCentered(preview, bytes, cols, "NO ES COMPROBANTE DE PAGO");

        WriteKeyValue(preview, bytes, cols, "Folio:", quotation.FolioDisplay, bold: true);
        WriteKeyValue(preview, bytes, cols, "Estado:", quotation.StatusText);
        if (!string.IsNullOrWhiteSpace(quotation.ConvertedSaleFolio))
        {
            WriteKeyValue(preview, bytes, cols, "Venta:", quotation.ConvertedSaleFolio);
        }

        WriteKeyValue(preview, bytes, cols, "Fecha:", FormatDateTime(quotation.CreatedAtUtc));
        WriteKeyValue(preview, bytes, cols, "Atendió:", quotation.CashierName);
        WriteKeyValue(preview, bytes, cols, "Cliente:", quotation.CustomerName);

        WriteSeparator(preview, bytes, cols, '-');
        WritePairLine(preview, bytes, cols, "Cant. Descripción", "Importe", bold: true);
        WriteSeparator(preview, bytes, cols, '-');

        foreach (var item in quotation.Items)
        {
            var qtyText = item.Quantity.ToString("0.####", CultureInfo.InvariantCulture);
            var left = $"{qtyText} {item.UnitSymbol} {item.ProductName}";
            WriteItemRow(preview, bytes, cols, left, FormatMoney(item.LineTotal));

            var detailParts = new List<string> { $"@ {FormatMoney(item.UnitPrice)}" };
            if (item.DiscountAmount > 0m)
            {
                var pct = item.DiscountPercent.HasValue
                    ? $"{item.DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}% "
                    : string.Empty;
                detailParts.Add($"Desc. {pct}-{FormatMoney(item.DiscountAmount)}");
            }

            WriteLeft(preview, bytes, cols, "  " + string.Join(" · ", detailParts));
        }

        WriteSeparator(preview, bytes, cols, '-');
        WritePairLine(preview, bytes, cols, "Subtotal:", FormatMoney(quotation.Subtotal));
        if (quotation.DiscountTotal > 0m)
        {
            WritePairLine(preview, bytes, cols, "Descuentos:", $"-{FormatMoney(quotation.DiscountTotal)}");
        }

        if (quotation.TaxTotal > 0m)
        {
            WritePairLine(preview, bytes, cols, "IVA:", FormatMoney(quotation.TaxTotal));
        }

        WritePairLine(preview, bytes, cols, "TOTAL:", FormatMoney(quotation.Total), bold: true, doubleHeight: true);

        if (!string.IsNullOrWhiteSpace(quotation.Notes))
        {
            WriteSeparator(preview, bytes, cols, '-');
            WriteLeft(preview, bytes, cols, $"Nota: {quotation.Notes}");
        }
    }

    private static void FormatCashCutBody(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        CashCutReceiptDocument cut)
    {
        WriteCentered(preview, bytes, cols, "CORTE DE CAJA", bold: true);
        WriteKeyValue(preview, bytes, cols, "Folio:", cut.FolioDisplay, bold: true);
        WriteKeyValue(preview, bytes, cols, "Estado:", cut.StatusText);
        WriteKeyValue(preview, bytes, cols, "Cajero:", cut.CashierName);
        WriteKeyValue(preview, bytes, cols, "Apertura:", FormatDateTime(cut.OpenedAtUtc));
        WriteKeyValue(preview, bytes, cols, "Cierre:", cut.ClosedAtUtc.HasValue ? FormatDateTime(cut.ClosedAtUtc.Value) : "En curso");

        WriteSeparator(preview, bytes, cols, '-');
        WriteCentered(preview, bytes, cols, "RESUMEN", bold: true);
        WriteSeparator(preview, bytes, cols, '-');

        foreach (var row in cut.Rows)
        {
            var sign = row.IsNegative && row.Total > 0m ? "-" : string.Empty;
            WritePairLine(preview, bytes, cols, row.Label, $"{sign}{FormatSignedMoney(row.Total)}", bold: row.IsBold);

            if (row.Card != 0m || row.Transfer != 0m)
            {
                var breakdown = $"  Ef:{FormatSignedMoney(row.Cash)} Tj:{FormatSignedMoney(row.Card)} Tr:{FormatSignedMoney(row.Transfer)}";
                WriteLeft(preview, bytes, cols, breakdown);
            }
        }

        WriteMovementSection(preview, bytes, cols, "DEPÓSITOS", cut.Deposits);
        WriteMovementSection(preview, bytes, cols, "RETIROS", cut.Withdrawals);
        WriteMovementSection(preview, bytes, cols, "DEVOLUCIONES", cut.Refunds);

        if (!string.IsNullOrWhiteSpace(cut.ClosingNotes))
        {
            WriteSeparator(preview, bytes, cols, '-');
            WriteLeft(preview, bytes, cols, $"Notas: {cut.ClosingNotes}");
        }
    }

    private static void WriteMovementSection(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        string title,
        IReadOnlyList<CashCutMovementItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        WriteSeparator(preview, bytes, cols, '-');
        WriteCentered(preview, bytes, cols, title, bold: true);
        foreach (var item in items)
        {
            var label = $"{item.OccurredAtUtc.ToLocalTime():HH:mm} {item.Concept}";
            WriteItemRow(preview, bytes, cols, label, FormatMoney(item.Amount));
        }
    }

    private static void FormatCashMovementBody(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        CashMovementReceiptDocument movement)
    {
        var heading = movement.IsDeposit ? "COMPROBANTE DE DEPÓSITO" : "COMPROBANTE DE RETIRO";
        WriteCentered(preview, bytes, cols, heading, bold: true);
        WriteKeyValue(preview, bytes, cols, "Caja:", movement.ShiftFolioDisplay, bold: true);
        WriteKeyValue(preview, bytes, cols, "Fecha:", FormatDateTime(movement.OccurredAtUtc));
        WriteKeyValue(preview, bytes, cols, "Motivo:", movement.ReasonLabel);
        if (!string.IsNullOrWhiteSpace(movement.ReferenceFolio))
        {
            WriteKeyValue(preview, bytes, cols, "Referencia:", movement.ReferenceFolio);
        }

        WriteKeyValue(preview, bytes, cols, "Concepto:", movement.Concept);
        WriteKeyValue(preview, bytes, cols, "Usuario:", movement.CashierName);

        WriteSeparator(preview, bytes, cols, '-');
        WritePairLine(preview, bytes, cols, "IMPORTE:", FormatMoney(movement.Amount), bold: true, doubleHeight: true);

        if (!string.IsNullOrWhiteSpace(movement.Notes))
        {
            WriteSeparator(preview, bytes, cols, '-');
            WriteLeft(preview, bytes, cols, $"Nota: {movement.Notes}");
        }

        WriteBlankLine(preview, bytes);
        WriteBlankLine(preview, bytes);
        WriteCentered(preview, bytes, cols, "______________________");
        WriteCentered(preview, bytes, cols, "Firma de conformidad");
    }

    private static void FormatTestBody(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        TestReceiptDocument test)
    {
        WriteCentered(preview, bytes, cols, "TICKET DE PRUEBA", bold: true);
        WriteKeyValue(preview, bytes, cols, "Fecha:", FormatDateTime(test.GeneratedAtUtc));
        WriteKeyValue(preview, bytes, cols, "Ancho:", $"{test.PaperWidthMm} mm ({cols} cols)");
        WriteKeyValue(preview, bytes, cols, "Impresora:", string.IsNullOrWhiteSpace(test.PrinterName) ? "No asignada" : test.PrinterName);
        WriteKeyValue(preview, bytes, cols, "Autocorte:", test.AutoCut ? "Sí" : "No");
        WriteSeparator(preview, bytes, cols, '-');
        WriteCentered(preview, bytes, cols, "Prueba de acentos y símbolos:");
        WriteCentered(preview, bytes, cols, "á é í ó ú ü ñ Á É Í Ó Ú Ü Ñ");
        WriteCentered(preview, bytes, cols, "¿Factura? ¡Sí! $1,234.50 MXN");
        WriteSeparator(preview, bytes, cols, '-');
        WritePairLine(preview, bytes, cols, "Ejemplo artículo:", "$100.00", bold: true);
        WriteLeft(preview, bytes, cols, "Si este texto está alineado, la");
        WriteLeft(preview, bytes, cols, "impresora está lista para usar.");
    }

    private static void WriteBlankLine(StringBuilder preview, List<byte> bytes)
    {
        preview.AppendLine();
        bytes.Add((byte)'\n');
    }

    private static void WriteSeparator(StringBuilder preview, List<byte> bytes, int cols, char ch)
    {
        var line = new string(ch, cols);
        bytes.AddRange(CmdAlignLeft);
        bytes.AddRange(CmdBoldOff);
        bytes.AddRange(CmdSizeNormal);
        bytes.AddRange(EscPosEncoding.GetBytes(line));
        bytes.Add((byte)'\n');
        preview.AppendLine(line);
    }

    private static void WriteCentered(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        string text,
        bool bold = false,
        bool doubleSize = false)
    {
        bytes.AddRange(CmdAlignCenter);
        bytes.AddRange(bold ? CmdBoldOn : CmdBoldOff);
        bytes.AddRange(doubleSize ? CmdSizeDouble : CmdSizeNormal);

        var wrapWidth = doubleSize ? Math.Max(10, cols / 2) : cols;
        foreach (var line in WrapText(text, wrapWidth))
        {
            bytes.AddRange(EscPosEncoding.GetBytes(line));
            bytes.Add((byte)'\n');

            var pad = Math.Max(0, (cols - line.Length) / 2);
            preview.Append(' ', pad);
            preview.AppendLine(line);
        }

        bytes.AddRange(CmdSizeNormal);
        bytes.AddRange(CmdBoldOff);
    }

    private static void WriteLeft(StringBuilder preview, List<byte> bytes, int cols, string text, bool bold = false)
    {
        bytes.AddRange(CmdAlignLeft);
        bytes.AddRange(bold ? CmdBoldOn : CmdBoldOff);
        bytes.AddRange(CmdSizeNormal);

        foreach (var line in WrapText(text, cols))
        {
            bytes.AddRange(EscPosEncoding.GetBytes(line));
            bytes.Add((byte)'\n');
            preview.AppendLine(line);
        }

        bytes.AddRange(CmdBoldOff);
    }

    private static void WriteKeyValue(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        string key,
        string value,
        bool bold = false)
    {
        WriteLeft(preview, bytes, cols, $"{key} {value}", bold);
    }

    private static void WritePairLine(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        string left,
        string right,
        bool bold = false,
        bool doubleHeight = false)
    {
        bytes.AddRange(CmdAlignLeft);
        bytes.AddRange(bold ? CmdBoldOn : CmdBoldOff);
        bytes.AddRange(doubleHeight ? CmdSizeDoubleHeight : CmdSizeNormal);

        var line = FormatTwoColumn(left, right, cols);
        bytes.AddRange(EscPosEncoding.GetBytes(line));
        bytes.Add((byte)'\n');
        preview.AppendLine(line);

        bytes.AddRange(CmdSizeNormal);
        bytes.AddRange(CmdBoldOff);
    }

    private static void WriteItemRow(
        StringBuilder preview,
        List<byte> bytes,
        int cols,
        string left,
        string right)
    {
        var maxLeft = Math.Max(8, cols - right.Length - 1);
        var wrapped = WrapText(left, maxLeft);

        bytes.AddRange(CmdAlignLeft);
        bytes.AddRange(CmdBoldOff);
        bytes.AddRange(CmdSizeNormal);

        if (wrapped.Count == 1)
        {
            var line = FormatTwoColumn(wrapped[0], right, cols);
            bytes.AddRange(EscPosEncoding.GetBytes(line));
            bytes.Add((byte)'\n');
            preview.AppendLine(line);
            return;
        }

        for (var i = 0; i < wrapped.Count - 1; i++)
        {
            bytes.AddRange(EscPosEncoding.GetBytes(wrapped[i]));
            bytes.Add((byte)'\n');
            preview.AppendLine(wrapped[i]);
        }

        var lastLine = FormatTwoColumn(wrapped[^1], right, cols);
        bytes.AddRange(EscPosEncoding.GetBytes(lastLine));
        bytes.Add((byte)'\n');
        preview.AppendLine(lastLine);
    }

    internal static string FormatTwoColumn(string left, string right, int cols)
    {
        var safeLeft = left ?? string.Empty;
        var safeRight = right ?? string.Empty;

        if (safeRight.Length >= cols)
        {
            return safeRight[..cols];
        }

        var maxLeft = cols - safeRight.Length - 1;
        if (maxLeft <= 0)
        {
            return safeRight.PadLeft(cols);
        }

        if (safeLeft.Length > maxLeft)
        {
            safeLeft = safeLeft[..maxLeft];
        }

        var spaces = cols - safeLeft.Length - safeRight.Length;
        return string.Concat(safeLeft, new string(' ', Math.Max(1, spaces)), safeRight);
    }

    internal static IReadOnlyList<string> WrapText(string? text, int maxWidth)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [string.Empty];
        }

        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = paragraph.TrimEnd();
            if (trimmed.Length == 0)
            {
                lines.Add(string.Empty);
                continue;
            }

            var start = 0;
            while (start < trimmed.Length)
            {
                var remaining = trimmed.Length - start;
                if (remaining <= maxWidth)
                {
                    lines.Add(trimmed[start..]);
                    break;
                }

                var breakIndex = trimmed.LastIndexOf(' ', start + maxWidth, maxWidth);
                if (breakIndex <= start)
                {
                    lines.Add(trimmed.Substring(start, maxWidth));
                    start += maxWidth;
                }
                else
                {
                    lines.Add(trimmed[start..breakIndex]);
                    start = breakIndex + 1;
                    while (start < trimmed.Length && trimmed[start] == ' ')
                    {
                        start++;
                    }
                }
            }
        }

        return lines.Count > 0 ? lines : [string.Empty];
    }

    private static string FormatMoney(decimal amount)
        => $"${amount.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string FormatSignedMoney(decimal amount)
        => amount < 0m
            ? $"-${Math.Abs(amount).ToString("N2", CultureInfo.InvariantCulture)}"
            : $"${amount.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string FormatDateTime(DateTimeOffset utc)
        => utc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
