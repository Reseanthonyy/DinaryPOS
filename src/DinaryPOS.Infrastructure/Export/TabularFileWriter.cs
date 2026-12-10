using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Infrastructure.Export;

/// <summary>
/// Native, dependency-free writer for CSV (UTF-8 with BOM) and modern Excel (.xlsx OOXML) workbooks.
/// </summary>
internal sealed class TabularFileWriter : ITabularFileWriter
{
    private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string OfficeDocRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = Utf8NoBom,
        Indent = false,
        OmitXmlDeclaration = false,
    };

    public async Task<Result> WriteFileAsync(
        string filePath,
        TabularExportFormat format,
        TabularExportDocument document,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Result.Failure(
                DomainError.Validation("CatalogExport.EmptyFilePath", "La ruta de destino es obligatoria."));
        }

        if (document.Headers.Count == 0)
        {
            return Result.Failure(
                DomainError.Validation("CatalogExport.EmptyHeaders", "El documento a exportar debe contener al menos una columna."));
        }

        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                var directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                switch (format)
                {
                    case TabularExportFormat.Csv:
                        WriteCsv(filePath, document, cancellationToken);
                        break;
                    case TabularExportFormat.Xlsx:
                        WriteXlsx(filePath, document, cancellationToken);
                        break;
                    default:
                        return Result.Failure(
                            DomainError.Validation("CatalogExport.UnsupportedFormat", "Formato de exportación no compatible."));
                }

                return Result.Success();
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result.Failure(
                DomainError.Validation(
                    "CatalogExport.WriteError",
                    $"No se pudo guardar el archivo de exportación: {ex.Message}"));
        }
    }

    private static void WriteCsv(
        string filePath,
        TabularExportDocument document,
        CancellationToken cancellationToken)
    {
        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream, Utf8WithBom);

        WriteCsvLine(writer, document.Headers);

        foreach (var row in document.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteCsvRow(writer, row, document.Headers.Count);
        }
    }

    private static void WriteCsvLine(TextWriter writer, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(',');
            }

            writer.Write(EscapeCsvField(values[i]));
        }

        writer.Write("\r\n");
    }

    private static void WriteCsvRow(TextWriter writer, IReadOnlyList<TabularCell> cells, int columnCount)
    {
        for (var i = 0; i < columnCount; i++)
        {
            if (i > 0)
            {
                writer.Write(',');
            }

            var value = i < cells.Count ? cells[i].Value : string.Empty;
            writer.Write(EscapeCsvField(value));
        }

        writer.Write("\r\n");
    }

    private static string EscapeCsvField(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var requiresQuotes = value.IndexOfAny([',', '"', '\r', '\n']) >= 0;
        if (!requiresQuotes)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static void WriteXlsx(
        string filePath,
        TabularExportDocument document,
        CancellationToken cancellationToken)
    {
        var sheets = new List<TabularExportSheet>(1 + (document.AdditionalSheets?.Count ?? 0))
        {
            new(document.SheetName, document.Headers, document.Rows),
        };

        if (document.AdditionalSheets is { Count: > 0 } extraSheets)
        {
            sheets.AddRange(extraSheets);
        }

        var uniqueNames = BuildUniqueSheetNames(sheets);

        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);

        WriteContentTypes(archive, sheets.Count);
        WriteRootRelationships(archive);
        WriteWorkbook(archive, uniqueNames);
        WriteWorkbookRelationships(archive, sheets.Count);
        WriteStyles(archive);

        for (var i = 0; i < sheets.Count; i++)
        {
            WriteWorksheet(archive, i + 1, sheets[i], cancellationToken);
        }
    }

    private static List<string> BuildUniqueSheetNames(List<TabularExportSheet> sheets)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(sheets.Count);

        foreach (var sheet in sheets)
        {
            var baseName = SanitizeSheetName(sheet.Name);
            var candidate = baseName;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                var suffixText = $" {suffix++}";
                var maxBase = Math.Max(1, 31 - suffixText.Length);
                var clipped = baseName.Length > maxBase ? baseName[..maxBase] : baseName;
                candidate = $"{clipped}{suffixText}";
            }

            result.Add(candidate);
        }

        return result;
    }

    private static void WriteContentTypes(ZipArchive archive, int sheetCount)
    {
        var entry = archive.CreateEntry("[Content_Types].xml");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        xml.WriteStartDocument();
        xml.WriteStartElement("Types", ContentTypesNs);

        WriteDefaultType(xml, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        WriteDefaultType(xml, "xml", "application/xml");
        WriteOverrideType(xml, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");

        for (var i = 1; i <= sheetCount; i++)
        {
            WriteOverrideType(
                xml,
                $"/xl/worksheets/sheet{i}.xml",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        }

        WriteOverrideType(xml, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");

        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteDefaultType(XmlWriter xml, string extension, string contentType)
    {
        xml.WriteStartElement("Default", ContentTypesNs);
        xml.WriteAttributeString("Extension", extension);
        xml.WriteAttributeString("ContentType", contentType);
        xml.WriteEndElement();
    }

    private static void WriteOverrideType(XmlWriter xml, string partName, string contentType)
    {
        xml.WriteStartElement("Override", ContentTypesNs);
        xml.WriteAttributeString("PartName", partName);
        xml.WriteAttributeString("ContentType", contentType);
        xml.WriteEndElement();
    }

    private static void WriteRootRelationships(ZipArchive archive)
    {
        var entry = archive.CreateEntry("_rels/.rels");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        xml.WriteStartDocument();
        xml.WriteStartElement("Relationships", PackageRelNs);
        xml.WriteStartElement("Relationship", PackageRelNs);
        xml.WriteAttributeString("Id", "rId1");
        xml.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument");
        xml.WriteAttributeString("Target", "xl/workbook.xml");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteWorkbook(ZipArchive archive, List<string> sheetNames)
    {
        var entry = archive.CreateEntry("xl/workbook.xml");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        xml.WriteStartDocument();
        xml.WriteStartElement("workbook", SpreadsheetNs);
        xml.WriteAttributeString("xmlns", "r", null, OfficeDocRelNs);

        xml.WriteStartElement("sheets", SpreadsheetNs);
        for (var i = 0; i < sheetNames.Count; i++)
        {
            var indexText = (i + 1).ToString(CultureInfo.InvariantCulture);
            xml.WriteStartElement("sheet", SpreadsheetNs);
            xml.WriteAttributeString("name", sheetNames[i]);
            xml.WriteAttributeString("sheetId", indexText);
            xml.WriteAttributeString("id", OfficeDocRelNs, $"rId{indexText}");
            xml.WriteEndElement();
        }

        xml.WriteEndElement();

        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteWorkbookRelationships(ZipArchive archive, int sheetCount)
    {
        var entry = archive.CreateEntry("xl/_rels/workbook.xml.rels");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        xml.WriteStartDocument();
        xml.WriteStartElement("Relationships", PackageRelNs);

        for (var i = 1; i <= sheetCount; i++)
        {
            var indexText = i.ToString(CultureInfo.InvariantCulture);
            xml.WriteStartElement("Relationship", PackageRelNs);
            xml.WriteAttributeString("Id", $"rId{indexText}");
            xml.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet");
            xml.WriteAttributeString("Target", $"worksheets/sheet{indexText}.xml");
            xml.WriteEndElement();
        }

        xml.WriteStartElement("Relationship", PackageRelNs);
        xml.WriteAttributeString("Id", $"rId{(sheetCount + 1).ToString(CultureInfo.InvariantCulture)}");
        xml.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles");
        xml.WriteAttributeString("Target", "styles.xml");
        xml.WriteEndElement();

        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteStyles(ZipArchive archive)
    {
        var entry = archive.CreateEntry("xl/styles.xml");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        xml.WriteStartDocument();
        xml.WriteStartElement("styleSheet", SpreadsheetNs);

        // Fonts: 0 = Regular, 1 = Header Bold
        xml.WriteStartElement("fonts", SpreadsheetNs);
        xml.WriteAttributeString("count", "2");
        WriteFont(xml, bold: false);
        WriteFont(xml, bold: true);
        xml.WriteEndElement();

        // Fills: 0 = none, 1 = gray125 (OOXML baseline), 2 = header muted fill
        xml.WriteStartElement("fills", SpreadsheetNs);
        xml.WriteAttributeString("count", "3");
        WritePatternFill(xml, "none", null);
        WritePatternFill(xml, "gray125", null);
        WritePatternFill(xml, "solid", "FFEFEFEF");
        xml.WriteEndElement();

        // Borders: 0 = none
        xml.WriteStartElement("borders", SpreadsheetNs);
        xml.WriteAttributeString("count", "1");
        xml.WriteStartElement("border", SpreadsheetNs);
        xml.WriteStartElement("left", SpreadsheetNs);
        xml.WriteEndElement();
        xml.WriteStartElement("right", SpreadsheetNs);
        xml.WriteEndElement();
        xml.WriteStartElement("top", SpreadsheetNs);
        xml.WriteEndElement();
        xml.WriteStartElement("bottom", SpreadsheetNs);
        xml.WriteEndElement();
        xml.WriteStartElement("diagonal", SpreadsheetNs);
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();

        // CellStyleXfs
        xml.WriteStartElement("cellStyleXfs", SpreadsheetNs);
        xml.WriteAttributeString("count", "1");
        xml.WriteStartElement("xf", SpreadsheetNs);
        xml.WriteAttributeString("numFmtId", "0");
        xml.WriteAttributeString("fontId", "0");
        xml.WriteAttributeString("fillId", "0");
        xml.WriteAttributeString("borderId", "0");
        xml.WriteEndElement();
        xml.WriteEndElement();

        // CellXfs: 0 = default, 1 = header, 2 = explicit text (@, numFmtId=49)
        xml.WriteStartElement("cellXfs", SpreadsheetNs);
        xml.WriteAttributeString("count", "3");

        xml.WriteStartElement("xf", SpreadsheetNs);
        xml.WriteAttributeString("numFmtId", "0");
        xml.WriteAttributeString("fontId", "0");
        xml.WriteAttributeString("fillId", "0");
        xml.WriteAttributeString("borderId", "0");
        xml.WriteAttributeString("xfId", "0");
        xml.WriteEndElement();

        xml.WriteStartElement("xf", SpreadsheetNs);
        xml.WriteAttributeString("numFmtId", "0");
        xml.WriteAttributeString("fontId", "1");
        xml.WriteAttributeString("fillId", "2");
        xml.WriteAttributeString("borderId", "0");
        xml.WriteAttributeString("xfId", "0");
        xml.WriteAttributeString("applyFont", "1");
        xml.WriteAttributeString("applyFill", "1");
        xml.WriteEndElement();

        xml.WriteStartElement("xf", SpreadsheetNs);
        xml.WriteAttributeString("numFmtId", "49");
        xml.WriteAttributeString("fontId", "0");
        xml.WriteAttributeString("fillId", "0");
        xml.WriteAttributeString("borderId", "0");
        xml.WriteAttributeString("xfId", "0");
        xml.WriteAttributeString("applyNumberFormat", "1");
        xml.WriteEndElement();

        xml.WriteEndElement();

        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteFont(XmlWriter xml, bool bold)
    {
        xml.WriteStartElement("font", SpreadsheetNs);
        if (bold)
        {
            xml.WriteStartElement("b", SpreadsheetNs);
            xml.WriteEndElement();
        }

        xml.WriteStartElement("sz", SpreadsheetNs);
        xml.WriteAttributeString("val", "11");
        xml.WriteEndElement();
        xml.WriteStartElement("name", SpreadsheetNs);
        xml.WriteAttributeString("val", "Calibri");
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WritePatternFill(XmlWriter xml, string patternType, string? rgb)
    {
        xml.WriteStartElement("fill", SpreadsheetNs);
        xml.WriteStartElement("patternFill", SpreadsheetNs);
        xml.WriteAttributeString("patternType", patternType);
        if (!string.IsNullOrEmpty(rgb))
        {
            xml.WriteStartElement("fgColor", SpreadsheetNs);
            xml.WriteAttributeString("rgb", rgb);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteWorksheet(
        ZipArchive archive,
        int sheetNumber,
        TabularExportSheet sheet,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry($"xl/worksheets/sheet{sheetNumber.ToString(CultureInfo.InvariantCulture)}.xml");
        using var entryStream = entry.Open();
        using var xml = XmlWriter.Create(entryStream, XmlSettings);

        var colCount = sheet.Headers.Count;
        var colLetters = new string[colCount];
        var maxLengths = new int[colCount];

        for (var c = 0; c < colCount; c++)
        {
            colLetters[c] = ToExcelColumnLetter(c);
            maxLengths[c] = Math.Max(10, sheet.Headers[c].Length + 2);
        }

        foreach (var row in sheet.Rows)
        {
            for (var c = 0; c < colCount && c < row.Count; c++)
            {
                var len = row[c].Value.Length + 2;
                if (len > maxLengths[c])
                {
                    maxLengths[c] = len;
                }
            }
        }

        xml.WriteStartDocument();
        xml.WriteStartElement("worksheet", SpreadsheetNs);

        // Freeze top header row
        xml.WriteStartElement("sheetViews", SpreadsheetNs);
        xml.WriteStartElement("sheetView", SpreadsheetNs);
        if (sheetNumber == 1)
        {
            xml.WriteAttributeString("tabSelected", "1");
        }

        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane", SpreadsheetNs);
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("activePane", "bottomLeft");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();

        // Column widths
        xml.WriteStartElement("cols", SpreadsheetNs);
        for (var c = 0; c < colCount; c++)
        {
            var width = Math.Clamp(maxLengths[c], 10, 42);
            var colIndex = (c + 1).ToString(CultureInfo.InvariantCulture);
            xml.WriteStartElement("col", SpreadsheetNs);
            xml.WriteAttributeString("min", colIndex);
            xml.WriteAttributeString("max", colIndex);
            xml.WriteAttributeString("width", width.ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("customWidth", "1");
            xml.WriteEndElement();
        }

        xml.WriteEndElement();

        // Sheet data
        xml.WriteStartElement("sheetData", SpreadsheetNs);

        // Row 1: headers
        xml.WriteStartElement("row", SpreadsheetNs);
        xml.WriteAttributeString("r", "1");
        for (var c = 0; c < colCount; c++)
        {
            WriteInlineStringCell(xml, $"{colLetters[c]}1", styleIndex: "1", sheet.Headers[c]);
        }

        xml.WriteEndElement();

        // Data rows
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var rowNumber = (r + 2).ToString(CultureInfo.InvariantCulture);
            var row = sheet.Rows[r];

            xml.WriteStartElement("row", SpreadsheetNs);
            xml.WriteAttributeString("r", rowNumber);

            for (var c = 0; c < colCount && c < row.Count; c++)
            {
                var cell = row[c];
                if (string.IsNullOrEmpty(cell.Value))
                {
                    continue;
                }

                var cellRef = $"{colLetters[c]}{rowNumber}";
                if (cell.Kind == TabularCellKind.Number)
                {
                    WriteNumberCell(xml, cellRef, cell.Value);
                }
                else
                {
                    WriteInlineStringCell(xml, cellRef, styleIndex: "2", cell.Value);
                }
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement(); // sheetData
        xml.WriteEndElement(); // worksheet
        xml.WriteEndDocument();
    }

    private static void WriteInlineStringCell(XmlWriter xml, string cellRef, string styleIndex, string value)
    {
        var sanitized = SanitizeXmlText(value);
        xml.WriteStartElement("c", SpreadsheetNs);
        xml.WriteAttributeString("r", cellRef);
        xml.WriteAttributeString("s", styleIndex);
        xml.WriteAttributeString("t", "inlineStr");
        xml.WriteStartElement("is", SpreadsheetNs);
        xml.WriteStartElement("t", SpreadsheetNs);
        if (sanitized.Length > 0 && (char.IsWhiteSpace(sanitized[0]) || char.IsWhiteSpace(sanitized[^1])))
        {
            xml.WriteAttributeString("xml", "space", null, "preserve");
        }

        xml.WriteString(sanitized);
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteNumberCell(XmlWriter xml, string cellRef, string numericValue)
    {
        xml.WriteStartElement("c", SpreadsheetNs);
        xml.WriteAttributeString("r", cellRef);
        xml.WriteAttributeString("t", "n");
        xml.WriteStartElement("v", SpreadsheetNs);
        xml.WriteString(numericValue);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static string SanitizeSheetName(string? name)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? "Productos" : name.Trim();
        var sb = new StringBuilder(Math.Min(trimmed.Length, 31));
        foreach (var ch in trimmed)
        {
            if (ch is '\\' or '/' or '?' or '*' or '[' or ']' or ':')
            {
                continue;
            }

            sb.Append(ch);
            if (sb.Length == 31)
            {
                break;
            }
        }

        return sb.Length == 0 ? "Productos" : sb.ToString();
    }

    private static string SanitizeXmlText(string text)
    {
        var hasInvalid = false;
        foreach (var ch in text)
        {
            if (ch < 0x20 && ch is not ('\t' or '\r' or '\n'))
            {
                hasInvalid = true;
                break;
            }
        }

        if (!hasInvalid)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch >= 0x20 || ch is '\t' or '\r' or '\n')
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static string ToExcelColumnLetter(int index)
    {
        var dividend = index + 1;
        var columnName = string.Empty;
        while (dividend > 0)
        {
            var modulo = (dividend - 1) % 26;
            columnName = Convert.ToChar('A' + modulo) + columnName;
            dividend = (dividend - modulo) / 26;
        }

        return columnName;
    }
}
