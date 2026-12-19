using System.Globalization;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DinaryPOS.Infrastructure.Printing;

public sealed class QuestPdfReceiptExporter : IReceiptPdfExporter
{
    static QuestPdfReceiptExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public Task ExportAsync(
        ReceiptDocument document,
        TicketPaperWidth paperWidth,
        string outputFilePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(outputFilePath))
        {
            throw new ArgumentException("La ruta de salida PDF es obligatoria.", nameof(outputFilePath));
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directory = Path.GetDirectoryName(outputFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var widthMm = paperWidth == TicketPaperWidth.Width58Mm ? 58f : 80f;
            var baseFontSize = paperWidth == TicketPaperWidth.Width58Mm ? 7f : 8.5f;
            var logoBytes = TryLoadLogoBytes(document.Business.LogoAbsolutePath);

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.ContinuousSize(widthMm, Unit.Millimetre);
                    page.Margin(3f, Unit.Millimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(style => style
                        .FontSize(baseFontSize)
                        .FontColor(Colors.Black));

                    page.Content().Column(col =>
                    {
                        col.Spacing(2f);

                        if (logoBytes is { Length: > 0 })
                        {
                            col.Item()
                                .AlignCenter()
                                .MaxWidth(paperWidth == TicketPaperWidth.Width58Mm ? 34f : 46f, Unit.Millimetre)
                                .MaxHeight(20f, Unit.Millimetre)
                                .Image(logoBytes)
                                .FitArea();
                        }

                        col.Item().AlignCenter().Text(document.Business.BusinessName)
                            .Bold()
                            .FontSize(baseFontSize + 2.5f);

                        if (!string.IsNullOrWhiteSpace(document.Business.TaxId))
                        {
                            col.Item().AlignCenter().Text($"RFC: {document.Business.TaxId}");
                        }

                        if (!string.IsNullOrWhiteSpace(document.Business.Address))
                        {
                            col.Item().AlignCenter().Text(document.Business.Address);
                        }

                        if (!string.IsNullOrWhiteSpace(document.Business.Phone))
                        {
                            col.Item().AlignCenter().Text($"Tel: {document.Business.Phone}");
                        }

                        if (!string.IsNullOrWhiteSpace(document.Business.HeaderMessage))
                        {
                            col.Item().AlignCenter().Text(document.Business.HeaderMessage);
                        }

                        col.Item().PaddingVertical(2f).LineHorizontal(0.8f).LineColor(Colors.Black);

                        switch (document)
                        {
                            case SaleReceiptDocument sale:
                                ComposeSale(col, sale, baseFontSize);
                                break;
                            case QuotationReceiptDocument quotation:
                                ComposeQuotation(col, quotation, baseFontSize);
                                break;
                            case CashCutReceiptDocument cut:
                                ComposeCashCut(col, cut, baseFontSize);
                                break;
                            case CashMovementReceiptDocument movement:
                                ComposeCashMovement(col, movement, baseFontSize);
                                break;
                            case TestReceiptDocument test:
                                ComposeTest(col, test);
                                break;
                        }

                        if (!string.IsNullOrWhiteSpace(document.Business.FooterMessage))
                        {
                            col.Item().PaddingVertical(2f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                            col.Item().AlignCenter().Text(document.Business.FooterMessage);
                        }
                    });
                });
            });

            pdf.GeneratePdf(outputFilePath);
        }, cancellationToken);
    }

    private static void ComposeSale(ColumnDescriptor col, SaleReceiptDocument sale, float baseFontSize)
    {
        if (sale.IsCancelled)
        {
            col.Item().AlignCenter().Text("*** CANCELADO ***").Bold();
        }

        if (sale.IsReprint)
        {
            col.Item().AlignCenter().Text("*** REIMPRESIÓN ***").Bold();
        }

        AddMetaRow(col, "Ticket:", sale.FolioDisplay, bold: true);
        AddMetaRow(col, "Fecha:", FormatDateTime(sale.SoldAtUtc));
        AddMetaRow(col, "Atendió:", sale.CashierName);
        AddMetaRow(col, "Cliente:", sale.CustomerName);

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        col.Item().Row(row =>
        {
            row.RelativeItem().Text("Cant. Descripción").Bold();
            row.ConstantItem(52f).AlignRight().Text("Importe").Bold();
        });

        col.Item().PaddingVertical(1f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        foreach (var item in sale.Items)
        {
            var qtyText = item.Quantity.ToString("0.####", CultureInfo.InvariantCulture);
            col.Item().Row(row =>
            {
                row.RelativeItem().Text($"{qtyText} {item.UnitSymbol} {item.ProductName}");
                row.ConstantItem(52f).AlignRight().Text(FormatMoney(item.LineTotal));
            });

            var parts = new List<string> { $"@ {FormatMoney(item.UnitPrice)}" };
            if (item.DiscountAmount > 0m)
            {
                var pct = item.DiscountPercent.HasValue
                    ? $"{item.DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}% "
                    : string.Empty;
                parts.Add($"Desc. {pct}-{FormatMoney(item.DiscountAmount)}");
            }

            if (item.ReturnedQuantity > 0m)
            {
                parts.Add($"Dev: {item.ReturnedQuantity.ToString("0.####", CultureInfo.InvariantCulture)}");
            }

            col.Item().PaddingLeft(6f).Text(string.Join(" · ", parts))
                .FontSize(Math.Max(6f, baseFontSize - 1f))
                .FontColor(Colors.Grey.Darken2);
        }

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        AddPairRow(col, "Subtotal:", FormatMoney(sale.Subtotal));
        if (sale.DiscountTotal > 0m)
        {
            AddPairRow(col, "Descuentos:", $"-{FormatMoney(sale.DiscountTotal)}");
        }

        if (sale.TaxTotal > 0m)
        {
            AddPairRow(col, "IVA:", FormatMoney(sale.TaxTotal));
        }

        col.Item().PaddingTop(1f).Row(row =>
        {
            row.RelativeItem().Text("TOTAL:").Bold().FontSize(baseFontSize + 2f);
            row.ConstantItem(64f).AlignRight().Text(FormatMoney(sale.Total)).Bold().FontSize(baseFontSize + 2f);
        });

        if (sale.RefundedAmount > 0m)
        {
            AddPairRow(col, "Devuelto:", $"-{FormatMoney(sale.RefundedAmount)}");
        }

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        if (sale.CashAmount > 0m)
        {
            AddPairRow(col, "Efectivo:", FormatMoney(sale.CashAmount));
        }

        if (sale.CardAmount > 0m)
        {
            AddPairRow(col, "Tarjeta:", FormatMoney(sale.CardAmount));
        }

        if (sale.TransferAmount > 0m)
        {
            AddPairRow(col, "Transferencia:", FormatMoney(sale.TransferAmount));
        }

        var received = sale.CashAmount + sale.CardAmount + sale.TransferAmount;
        if (received > 0m)
        {
            AddPairRow(col, "Recibido:", FormatMoney(received));
        }

        if (sale.ChangeAmount > 0m)
        {
            AddPairRow(col, "Cambio:", FormatMoney(sale.ChangeAmount), bold: true);
        }

        if (!string.IsNullOrWhiteSpace(sale.Notes))
        {
            col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
            col.Item().Text($"Nota: {sale.Notes}");
        }
    }

    private static void ComposeQuotation(ColumnDescriptor col, QuotationReceiptDocument quotation, float baseFontSize)
    {
        col.Item().AlignCenter().Text("*** COTIZACIÓN ***").Bold().FontSize(baseFontSize + 1f);
        col.Item().AlignCenter().Text("NO ES COMPROBANTE DE PAGO")
            .FontSize(Math.Max(5.8f, baseFontSize - 1f))
            .FontColor(Colors.Grey.Darken2);

        AddMetaRow(col, "Folio:", quotation.FolioDisplay, bold: true);
        AddMetaRow(col, "Estado:", quotation.StatusText);
        if (!string.IsNullOrWhiteSpace(quotation.ConvertedSaleFolio))
        {
            AddMetaRow(col, "Venta:", quotation.ConvertedSaleFolio);
        }

        AddMetaRow(col, "Fecha:", FormatDateTime(quotation.CreatedAtUtc));
        AddMetaRow(col, "Atendió:", quotation.CashierName);
        AddMetaRow(col, "Cliente:", quotation.CustomerName);

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        col.Item().Row(row =>
        {
            row.RelativeItem().Text("Cant. Descripción").Bold();
            row.ConstantItem(52f).AlignRight().Text("Importe").Bold();
        });

        col.Item().PaddingVertical(1f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        foreach (var item in quotation.Items)
        {
            var qtyText = item.Quantity.ToString("0.####", CultureInfo.InvariantCulture);
            col.Item().Row(row =>
            {
                row.RelativeItem().Text($"{qtyText} {item.UnitSymbol} {item.ProductName}");
                row.ConstantItem(52f).AlignRight().Text(FormatMoney(item.LineTotal));
            });

            var parts = new List<string> { $"@ {FormatMoney(item.UnitPrice)}" };
            if (item.DiscountAmount > 0m)
            {
                var pct = item.DiscountPercent.HasValue
                    ? $"{item.DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}% "
                    : string.Empty;
                parts.Add($"Desc. {pct}-{FormatMoney(item.DiscountAmount)}");
            }

            col.Item().PaddingLeft(6f).Text(string.Join(" · ", parts))
                .FontSize(Math.Max(6f, baseFontSize - 1f))
                .FontColor(Colors.Grey.Darken2);
        }

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        AddPairRow(col, "Subtotal:", FormatMoney(quotation.Subtotal));
        if (quotation.DiscountTotal > 0m)
        {
            AddPairRow(col, "Descuentos:", $"-{FormatMoney(quotation.DiscountTotal)}");
        }

        if (quotation.TaxTotal > 0m)
        {
            AddPairRow(col, "IVA:", FormatMoney(quotation.TaxTotal));
        }

        col.Item().PaddingTop(1f).Row(row =>
        {
            row.RelativeItem().Text("TOTAL:").Bold().FontSize(baseFontSize + 2f);
            row.ConstantItem(64f).AlignRight().Text(FormatMoney(quotation.Total)).Bold().FontSize(baseFontSize + 2f);
        });

        if (!string.IsNullOrWhiteSpace(quotation.Notes))
        {
            col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
            col.Item().Text($"Nota: {quotation.Notes}");
        }
    }

    private static void ComposeCashCut(ColumnDescriptor col, CashCutReceiptDocument cut, float baseFontSize)
    {
        col.Item().AlignCenter().Text("CORTE DE CAJA").Bold().FontSize(baseFontSize + 1f);
        AddMetaRow(col, "Folio:", cut.FolioDisplay, bold: true);
        AddMetaRow(col, "Estado:", cut.StatusText);
        AddMetaRow(col, "Cajero:", cut.CashierName);
        AddMetaRow(col, "Apertura:", FormatDateTime(cut.OpenedAtUtc));
        AddMetaRow(col, "Cierre:", cut.ClosedAtUtc.HasValue ? FormatDateTime(cut.ClosedAtUtc.Value) : "En curso");

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        foreach (var row in cut.Rows)
        {
            var sign = row.IsNegative && row.Total > 0m ? "-" : string.Empty;
            AddPairRow(col, row.Label, $"{sign}{FormatSignedMoney(row.Total)}", bold: row.IsBold);

            if (row.Card != 0m || row.Transfer != 0m)
            {
                col.Item().PaddingLeft(4f)
                    .Text($"Ef:{FormatSignedMoney(row.Cash)}  Tj:{FormatSignedMoney(row.Card)}  Tr:{FormatSignedMoney(row.Transfer)}")
                    .FontSize(Math.Max(5.8f, baseFontSize - 1.2f))
                    .FontColor(Colors.Grey.Darken2);
            }
        }

        ComposeMovementSection(col, "DEPÓSITOS", cut.Deposits);
        ComposeMovementSection(col, "RETIROS", cut.Withdrawals);
        ComposeMovementSection(col, "DEVOLUCIONES", cut.Refunds);

        if (!string.IsNullOrWhiteSpace(cut.ClosingNotes))
        {
            col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
            col.Item().Text($"Notas: {cut.ClosingNotes}");
        }
    }

    private static void ComposeMovementSection(
        ColumnDescriptor col,
        string title,
        IReadOnlyList<CashCutMovementItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
        col.Item().AlignCenter().Text(title).Bold();

        foreach (var item in items)
        {
            AddPairRow(col, $"{item.OccurredAtUtc.ToLocalTime():HH:mm} {item.Concept}", FormatMoney(item.Amount));
        }
    }

    private static void ComposeCashMovement(ColumnDescriptor col, CashMovementReceiptDocument movement, float baseFontSize)
    {
        var heading = movement.IsDeposit ? "COMPROBANTE DE DEPÓSITO" : "COMPROBANTE DE RETIRO";
        col.Item().AlignCenter().Text(heading).Bold().FontSize(baseFontSize + 0.5f);
        AddMetaRow(col, "Caja:", movement.ShiftFolioDisplay, bold: true);
        AddMetaRow(col, "Fecha:", FormatDateTime(movement.OccurredAtUtc));
        AddMetaRow(col, "Motivo:", movement.ReasonLabel);
        if (!string.IsNullOrWhiteSpace(movement.ReferenceFolio))
        {
            AddMetaRow(col, "Referencia:", movement.ReferenceFolio);
        }

        AddMetaRow(col, "Concepto:", movement.Concept);
        AddMetaRow(col, "Usuario:", movement.CashierName);

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);

        col.Item().Row(row =>
        {
            row.RelativeItem().Text("IMPORTE:").Bold().FontSize(baseFontSize + 2f);
            row.ConstantItem(64f).AlignRight().Text(FormatMoney(movement.Amount)).Bold().FontSize(baseFontSize + 2f);
        });

        if (!string.IsNullOrWhiteSpace(movement.Notes))
        {
            col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
            col.Item().Text($"Nota: {movement.Notes}");
        }

        col.Item().PaddingTop(18f).AlignCenter().Text("________________________");
        col.Item().AlignCenter().Text("Firma de conformidad");
    }

    private static void ComposeTest(ColumnDescriptor col, TestReceiptDocument test)
    {
        col.Item().AlignCenter().Text("TICKET DE PRUEBA").Bold();
        AddMetaRow(col, "Fecha:", FormatDateTime(test.GeneratedAtUtc));
        AddMetaRow(col, "Ancho:", $"{test.PaperWidthMm} mm");
        AddMetaRow(col, "Impresora:", string.IsNullOrWhiteSpace(test.PrinterName) ? "No asignada" : test.PrinterName);
        AddMetaRow(col, "Autocorte:", test.AutoCut ? "Sí" : "No");

        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
        col.Item().AlignCenter().Text("Prueba de acentos y símbolos:");
        col.Item().AlignCenter().Text("á é í ó ú ü ñ Á É Í Ó Ú Ü Ñ");
        col.Item().AlignCenter().Text("¿Factura? ¡Sí! $1,234.50 MXN");
        col.Item().PaddingVertical(1.5f).LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
        AddPairRow(col, "Ejemplo artículo:", "$100.00", bold: true);
    }

    private static void AddMetaRow(ColumnDescriptor col, string label, string value, bool bold = false)
    {
        col.Item().Text(text =>
        {
            var labelSpan = text.Span($"{label} ");
            if (bold)
            {
                labelSpan.Bold();
                text.Span(value).Bold();
            }
            else
            {
                text.Span(value);
            }
        });
    }

    private static void AddPairRow(ColumnDescriptor col, string left, string right, bool bold = false)
    {
        col.Item().Row(row =>
        {
            var leftItem = row.RelativeItem().Text(left);
            var rightItem = row.ConstantItem(60f).AlignRight().Text(right);
            if (bold)
            {
                leftItem.Bold();
                rightItem.Bold();
            }
        });
    }

    private static byte[]? TryLoadLogoBytes(string? absolutePath)
    {
        if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
        {
            return null;
        }

        try
        {
            return File.ReadAllBytes(absolutePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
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
