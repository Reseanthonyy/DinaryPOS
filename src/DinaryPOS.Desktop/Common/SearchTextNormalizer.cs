using System.Globalization;
using System.Text;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Accent- and case-insensitive search text matcher for in-memory filtered tables.
/// </summary>
internal static class SearchTextNormalizer
{
    public static bool Matches(string? value, string normalizedTerm)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (value.Contains(normalizedTerm, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (Ascii.IsValid(value))
        {
            return false;
        }

        return Normalize(value).Contains(normalizedTerm, StringComparison.Ordinal);
    }

    public static string Normalize(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }
}
