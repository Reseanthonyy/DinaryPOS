using System.Globalization;
using System.Text;

namespace DinaryPOS.Application.Features.Inventory.ImportProducts;

/// <summary>
/// Pure helper logic for header detection, column auto-mapping, numeric cleanup,
/// and anomaly detection during CSV/XLSX catalog import.
/// </summary>
public static class CatalogImportAnalyzer
{
    public static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static int DetectHeaderRowIndex(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (rows.Count == 0)
        {
            return 0;
        }

        var maxScan = Math.Min(rows.Count, 10);
        var bestIndex = 0;
        var bestScore = int.MinValue;

        for (var i = 0; i < maxScan; i++)
        {
            var row = rows[i];
            var nonEmpty = row.Count(c => !string.IsNullOrWhiteSpace(c));
            if (nonEmpty == 0)
            {
                continue;
            }

            var mappedHits = row.Count(c => SuggestFieldForHeader(c) != CatalogImportField.Ignore);
            var score = (mappedHits * 10) + Math.Min(nonEmpty, 8);

            // Title banner rows usually have only 1 populated cell and 0-1 keyword hits
            if (nonEmpty == 1 && mappedHits <= 1)
            {
                score -= 20;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    public static CatalogImportField SuggestFieldForHeader(string? headerName)
    {
        var key = NormalizeKey(headerName);
        if (string.IsNullOrEmpty(key))
        {
            return CatalogImportField.Ignore;
        }

        if (ContainsAny(key, "iva", "impuesto", "tax"))
        {
            return CatalogImportField.TaxRate;
        }

        if (ContainsAny(key, "mayoreo", "wholesale"))
        {
            return ContainsAny(key, "precio", "costo", "pvp", "price")
                ? CatalogImportField.WholesalePrice
                : CatalogImportField.WholesaleMinQuantity;
        }

        if (ContainsAny(key, "codigo", "barras", "barcode", "sku", "upc", "ean"))
        {
            return CatalogImportField.Barcode;
        }

        if (ContainsAny(key, "minim", "min_stock", "minstock", "reorden"))
        {
            return CatalogImportField.MinStock;
        }

        if (ContainsAny(key, "compra", "costo", "cost"))
        {
            return CatalogImportField.PurchasePrice;
        }

        if (ContainsAny(key, "venta", "pvp", "precio"))
        {
            return CatalogImportField.SalePrice;
        }

        if (ContainsAny(key, "existencia", "stock", "inventario", "cantidad"))
        {
            return CatalogImportField.CurrentStock;
        }

        if (ContainsAny(key, "nombre", "producto", "articulo", "concepto"))
        {
            return CatalogImportField.Name;
        }

        if (ContainsAny(key, "proveedor", "supplier", "distribuidor"))
        {
            return CatalogImportField.Supplier;
        }

        if (ContainsAny(key, "categoria", "departamento", "linea", "familia"))
        {
            return CatalogImportField.Category;
        }

        if (ContainsAny(key, "referencia", "ubicacion", "anaquel", "pasillo"))
        {
            return CatalogImportField.LocationReference;
        }

        if (ContainsAny(key, "unidad", "medida", "uom"))
        {
            return CatalogImportField.UnitOfMeasure;
        }

        if (ContainsAny(key, "descripcion", "detalle", "nota"))
        {
            return CatalogImportField.Description;
        }

        return CatalogImportField.Ignore;
    }

    public static string? NormalizeBarcode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();

        // Strip Excel text-escape leading apostrophe when followed by a digit
        if (trimmed.Length > 1 && trimmed[0] == '\'' && char.IsDigit(trimmed[1]))
        {
            trimmed = trimmed[1..].Trim();
        }

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    public static bool TryParseDecimalCell(string? raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Trim()
            .Replace("$", string.Empty, StringComparison.Ordinal)
            .Replace("MXN", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty, StringComparison.Ordinal);

        if (string.IsNullOrEmpty(cleaned))
        {
            return false;
        }

        // Normalize comma usage: thousands separator (1,250.50 or 1,000) vs decimal comma (12,50)
        if (cleaned.Contains(',') && cleaned.Contains('.'))
        {
            cleaned = cleaned.Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else if (cleaned.Contains(','))
        {
            var commaIndex = cleaned.LastIndexOf(',');
            var digitsAfterComma = cleaned.Length - commaIndex - 1;
            cleaned = digitsAfterComma == 3
                ? cleaned.Replace(",", string.Empty, StringComparison.Ordinal)
                : cleaned.Replace(',', '.');
        }

        return decimal.TryParse(cleaned, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    public static bool HasUnusualBarcodeSymbols(string? barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode))
        {
            return false;
        }

        foreach (var ch in barcode)
        {
            if (!(char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.'))
            {
                return true;
            }
        }

        return false;
    }

    public static bool LooksLikeSwappedBarcodeAndName(string? barcode, string? name)
    {
        var cleanBarcode = barcode?.Trim() ?? string.Empty;
        var cleanName = name?.Trim() ?? string.Empty;

        if (cleanBarcode.Length < 3 || cleanName.Length < 5)
        {
            return false;
        }

        var barcodeLetters = cleanBarcode.Count(char.IsLetter);
        var barcodeDigits = cleanBarcode.Count(char.IsDigit);
        var barcodeLooksLikeProductText =
            (cleanBarcode.Contains(' ') && barcodeLetters >= 3) ||
            (barcodeLetters >= 4 && barcodeDigits <= 2);

        if (!barcodeLooksLikeProductText)
        {
            return false;
        }

        var nameDigits = cleanName.Count(char.IsDigit);
        var nameHasSpaces = cleanName.Contains(' ');
        var nameLooksLikeBarcode =
            !nameHasSpaces &&
            nameDigits >= 5 &&
            (nameDigits * 1.0 / cleanName.Length) >= 0.70;

        return nameLooksLikeBarcode;
    }

    private static bool ContainsAny(string text, params string[] terms)
    {
        foreach (var term in terms)
        {
            if (text.Contains(term, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
