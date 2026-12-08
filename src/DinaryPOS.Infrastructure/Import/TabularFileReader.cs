using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Infrastructure.Import;

/// <summary>
/// Streaming, low-memory native reader for CSV (UTF-8 / Latin-1) and modern Excel (.xlsx OOXML) workbooks.
/// </summary>
internal sealed class TabularFileReader : ITabularFileReader
{
    private const int MaxSupportedColumnIndex = 2048;

    private static readonly XmlReaderSettings StreamingXmlSettings = new()
    {
        IgnoreWhitespace = true,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        DtdProcessing = DtdProcessing.Prohibit,
    };

    public async Task<Result<TabularWorkbookData>> ReadFileAsync(
        string filePath,
        IProgress<CatalogImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.NotFound("CatalogImport.FileNotFound", "No se encontró el archivo seleccionado."));
        }

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var fileName = Path.GetFileName(filePath);

        if (ext == ".xls")
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.Validation(
                    "CatalogImport.LegacyXlsNotSupported",
                    "El formato antiguo .xls no es compatible directamente. Ábrelo en Excel o LibreOffice y guárdalo como .xlsx o .csv."));
        }

        if (ext is not (".csv" or ".txt" or ".xlsx"))
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.Validation(
                    "CatalogImport.UnsupportedFormat",
                    "Formato no compatible. Selecciona un archivo .xlsx o .csv."));
        }

        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new CatalogImportProgress("Leyendo archivo...", 0, 0, IsIndeterminate: true));

                return ext switch
                {
                    ".csv" or ".txt" => Result.Success(ReadCsv(filePath, fileName, progress, cancellationToken)),
                    ".xlsx" => ReadXlsx(filePath, fileName, progress, cancellationToken),
                    _ => Result.Failure<TabularWorkbookData>(
                        DomainError.Validation("CatalogImport.UnsupportedFormat", "Formato no compatible.")),
                };
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or XmlException)
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.Validation(
                    "CatalogImport.ReadError",
                    $"No se pudo leer el archivo ({ex.Message}). Verifica que no esté dañado o abierto con bloqueo exclusivo."));
        }
    }

    private static TabularWorkbookData ReadCsv(
        string filePath,
        string fileName,
        IProgress<CatalogImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var bytes = File.ReadAllBytes(filePath);
        cancellationToken.ThrowIfCancellationRequested();

        var text = DecodeCsvText(bytes);
        var delimiter = DetectDelimiter(text);
        var rows = ParseCsvRows(text, delimiter, progress, cancellationToken);

        var sheet = new TabularSheetData("CSV", rows);
        return new TabularWorkbookData(fileName, [sheet]);
    }

    private static string DecodeCsvText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Spanish Excel CSV exports often save in Windows-1252 / Latin-1
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static char DetectDelimiter(string text)
    {
        var commaCount = 0;
        var semicolonCount = 0;
        var tabCount = 0;

        var linesChecked = 0;
        var inQuotes = false;
        for (var i = 0; i < text.Length && linesChecked < 5; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (!inQuotes && ch is '\n' or '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                linesChecked++;
            }
            else if (!inQuotes)
            {
                switch (ch)
                {
                    case ',':
                        commaCount++;
                        break;
                    case ';':
                        semicolonCount++;
                        break;
                    case '\t':
                        tabCount++;
                        break;
                }
            }
        }

        if (semicolonCount > commaCount && semicolonCount >= tabCount)
        {
            return ';';
        }

        if (tabCount > commaCount && tabCount > semicolonCount)
        {
            return '\t';
        }

        return ',';
    }

    private static List<IReadOnlyList<string>> ParseCsvRows(
        string text,
        char delimiter,
        IProgress<CatalogImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var rows = new List<IReadOnlyList<string>>();
        var currentRow = new List<string>();
        var currentCell = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        currentCell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentCell.Append(ch);
                }

                continue;
            }

            if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == delimiter)
            {
                currentRow.Add(currentCell.ToString());
                currentCell.Clear();
            }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                currentRow.Add(currentCell.ToString());
                currentCell.Clear();
                FlushCsvRow(currentRow, rows, progress, cancellationToken);
                currentRow.Clear();
            }
            else
            {
                currentCell.Append(ch);
            }
        }

        if (currentCell.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentCell.ToString());
            FlushCsvRow(currentRow, rows, progress, cancellationToken);
        }

        return rows;
    }

    private static void FlushCsvRow(
        List<string> currentRow,
        List<IReadOnlyList<string>> rows,
        IProgress<CatalogImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var lastNonEmpty = -1;
        for (var i = currentRow.Count - 1; i >= 0; i--)
        {
            if (!string.IsNullOrWhiteSpace(currentRow[i]))
            {
                lastNonEmpty = i;
                break;
            }
        }

        if (lastNonEmpty < 0)
        {
            return;
        }

        var trimmedRow = new string[lastNonEmpty + 1];
        for (var i = 0; i <= lastNonEmpty; i++)
        {
            trimmedRow[i] = currentRow[i];
        }

        rows.Add(trimmedRow);

        if (rows.Count % 250 == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new CatalogImportProgress($"Leyendo filas ({rows.Count:N0})...", rows.Count, 0, IsIndeterminate: true));
        }
    }

    private static Result<TabularWorkbookData> ReadXlsx(
        string filePath,
        string fileName,
        IProgress<CatalogImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        if (workbookEntry is null)
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.Validation("CatalogImport.InvalidXlsx", "El archivo .xlsx no contiene una estructura válida de libro de Excel."));
        }

        progress?.Report(new CatalogImportProgress("Leyendo estructura del libro Excel...", 0, 0, IsIndeterminate: true));
        var rels = LoadWorkbookRelationships(archive, cancellationToken);
        var sharedStrings = LoadSharedStrings(archive, cancellationToken);
        var sheetMetadata = LoadWorkbookSheets(workbookEntry, cancellationToken);

        var sheets = new List<TabularSheetData>(sheetMetadata.Count);
        for (var idx = 0; idx < sheetMetadata.Count; idx++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (sheetName, relId) = sheetMetadata[idx];

            var targetPath = relId is not null && rels.TryGetValue(relId, out var resolved)
                ? resolved
                : $"xl/worksheets/sheet{idx + 1}.xml";

            var entry = archive.GetEntry(targetPath);
            if (entry is null)
            {
                continue;
            }

            progress?.Report(new CatalogImportProgress($"Leyendo hoja \"{sheetName}\"...", 0, 0, IsIndeterminate: true));
            using var sheetStream = entry.Open();
            var parsedRows = ParseWorksheetRowsStreaming(sheetStream, sharedStrings, progress, cancellationToken);
            sheets.Add(new TabularSheetData(sheetName, parsedRows));
        }

        if (sheets.Count == 0)
        {
            return Result.Failure<TabularWorkbookData>(
                DomainError.Validation("CatalogImport.NoSheets", "No se encontraron hojas con datos dentro del archivo .xlsx."));
        }

        return Result.Success(new TabularWorkbookData(fileName, sheets));
    }

    private static List<(string Name, string? RelId)> LoadWorkbookSheets(
        ZipArchiveEntry workbookEntry,
        CancellationToken cancellationToken)
    {
        var sheets = new List<(string Name, string? RelId)>();
        using var wbStream = workbookEntry.Open();
        using var reader = XmlReader.Create(wbStream, StreamingXmlSettings);

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "sheet")
            {
                var name = reader.GetAttribute("name") ?? $"Hoja {sheets.Count + 1}";
                string? relId = null;
                if (reader.MoveToFirstAttribute())
                {
                    do
                    {
                        if (reader.LocalName == "id")
                        {
                            relId = reader.Value;
                            break;
                        }
                    }
                    while (reader.MoveToNextAttribute());

                    reader.MoveToElement();
                }

                sheets.Add((name, relId));
            }
        }

        return sheets;
    }

    private static Dictionary<string, string> LoadWorkbookRelationships(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var relsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels");
        if (relsEntry is null)
        {
            return map;
        }

        using var relStream = relsEntry.Open();
        using var reader = XmlReader.Create(relStream, StreamingXmlSettings);

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship")
            {
                var id = reader.GetAttribute("Id");
                var target = reader.GetAttribute("Target");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target))
                {
                    continue;
                }

                var normalizedTarget = target.TrimStart('/');
                if (!normalizedTarget.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
                {
                    normalizedTarget = $"xl/{normalizedTarget}";
                }

                map[id] = normalizedTarget;
            }
        }

        return map;
    }

    private static List<string> LoadSharedStrings(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var list = new List<string>();
        var sstEntry = archive.GetEntry("xl/sharedStrings.xml");
        if (sstEntry is null)
        {
            return list;
        }

        using var sstStream = sstEntry.Open();
        using var reader = XmlReader.Create(sstStream, StreamingXmlSettings);

        var buffer = new StringBuilder();
        var insideSi = false;
        var phoneticDepth = 0;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.LocalName == "si")
                {
                    buffer.Clear();
                    if (reader.IsEmptyElement)
                    {
                        list.Add(string.Empty);
                    }
                    else
                    {
                        insideSi = true;
                        phoneticDepth = 0;
                    }
                }
                else if (insideSi && reader.LocalName == "rPh" && !reader.IsEmptyElement)
                {
                    phoneticDepth++;
                }
                else if (insideSi && phoneticDepth == 0 && reader.LocalName == "t" && !reader.IsEmptyElement)
                {
                    buffer.Append(ReadElementInnerText(reader));
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (insideSi && reader.LocalName == "rPh" && phoneticDepth > 0)
                {
                    phoneticDepth--;
                }
                else if (insideSi && reader.LocalName == "si")
                {
                    list.Add(buffer.ToString());
                    buffer.Clear();
                    insideSi = false;
                    phoneticDepth = 0;
                }
            }
        }

        return list;
    }

    private static List<IReadOnlyList<string>> ParseWorksheetRowsStreaming(
        Stream sheetStream,
        IReadOnlyList<string> sharedStrings,
        IProgress<CatalogImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var rows = new List<IReadOnlyList<string>>();
        var nonEmptyCells = new List<(int Col, string Value)>();
        var inlineBuffer = new StringBuilder();

        using var reader = XmlReader.Create(sheetStream, StreamingXmlSettings);

        var insideRow = false;
        var insideCell = false;
        var fallbackColIndex = 0;
        var currentColIndex = 0;
        string? currentCellType = null;
        string? currentCellRawValue = null;
        var hasContentInRow = false;
        var maxColInRow = -1;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.LocalName == "row")
                {
                    if (!reader.IsEmptyElement)
                    {
                        insideRow = true;
                        insideCell = false;
                        fallbackColIndex = 0;
                        nonEmptyCells.Clear();
                        hasContentInRow = false;
                        maxColInRow = -1;
                    }
                }
                else if (insideRow && reader.LocalName == "c")
                {
                    var cellRef = reader.GetAttribute("r");
                    var cellType = reader.GetAttribute("t");
                    var colIndex = string.IsNullOrWhiteSpace(cellRef)
                        ? fallbackColIndex
                        : ParseColumnIndexFromReference(cellRef);
                    fallbackColIndex = colIndex + 1;

                    if (!reader.IsEmptyElement)
                    {
                        insideCell = true;
                        currentColIndex = colIndex;
                        currentCellType = cellType;
                        currentCellRawValue = null;
                        inlineBuffer.Clear();
                    }
                }
                else if (insideCell && currentCellType == "inlineStr" && reader.LocalName == "t" && !reader.IsEmptyElement)
                {
                    inlineBuffer.Append(ReadElementInnerText(reader));
                }
                else if (insideCell && currentCellType != "inlineStr" && reader.LocalName == "v" && !reader.IsEmptyElement)
                {
                    currentCellRawValue = ReadElementInnerText(reader);
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (insideCell && reader.LocalName == "c")
                {
                    var raw = currentCellType == "inlineStr"
                        ? inlineBuffer.ToString()
                        : currentCellRawValue;

                    var formatted = FormatCellValue(currentCellType, raw, sharedStrings);
                    if (!string.IsNullOrEmpty(formatted) && currentColIndex >= 0 && currentColIndex < MaxSupportedColumnIndex)
                    {
                        nonEmptyCells.Add((currentColIndex, formatted));
                        if (!string.IsNullOrWhiteSpace(formatted))
                        {
                            hasContentInRow = true;
                        }

                        if (currentColIndex > maxColInRow)
                        {
                            maxColInRow = currentColIndex;
                        }
                    }

                    insideCell = false;
                    currentCellType = null;
                    currentCellRawValue = null;
                    inlineBuffer.Clear();
                }
                else if (insideRow && reader.LocalName == "row")
                {
                    if (hasContentInRow && maxColInRow >= 0)
                    {
                        var rowArray = new string[maxColInRow + 1];
                        Array.Fill(rowArray, string.Empty);
                        foreach (var (col, val) in nonEmptyCells)
                        {
                            rowArray[col] = val;
                        }

                        rows.Add(rowArray);

                        if (rows.Count % 250 == 0)
                        {
                            progress?.Report(new CatalogImportProgress($"Leyendo filas Excel ({rows.Count:N0})...", rows.Count, 0, IsIndeterminate: true));
                        }
                    }

                    insideRow = false;
                    insideCell = false;
                    nonEmptyCells.Clear();
                }
            }
        }

        return rows;
    }

    private static string ReadElementInnerText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var depth = 1;
        while (depth > 0 && reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    sb.Append(reader.Value);
                    break;
                case XmlNodeType.Element when !reader.IsEmptyElement:
                    depth++;
                    break;
                case XmlNodeType.EndElement:
                    depth--;
                    break;
            }
        }

        return sb.ToString();
    }

    private static int ParseColumnIndexFromReference(string cellRef)
    {
        var colIndex = 0;
        foreach (var ch in cellRef)
        {
            if (char.IsLetter(ch))
            {
                colIndex = (colIndex * 26) + (char.ToUpperInvariant(ch) - 'A' + 1);
            }
            else
            {
                break;
            }
        }

        return Math.Max(0, colIndex - 1);
    }

    private static string FormatCellValue(string? type, string? raw, IReadOnlyList<string> sharedStrings)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        if (type == "inlineStr")
        {
            return raw;
        }

        if (type == "s")
        {
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx) &&
                   idx >= 0 &&
                   idx < sharedStrings.Count
                ? sharedStrings[idx]
                : string.Empty;
        }

        if (type is "str" or "e")
        {
            return raw;
        }

        if (type == "b")
        {
            return raw == "1" ? "TRUE" : "FALSE";
        }

        // Convert scientific notation numeric values (e.g. 7.501055300075E+12) cleanly without precision loss
        if ((raw.Contains('E') || raw.Contains('e')) &&
            decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDecimal))
        {
            return parsedDecimal.ToString("G29", CultureInfo.InvariantCulture);
        }

        return raw;
    }
}
