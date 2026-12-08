using System.Globalization;
using System.Text;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal static class SearchTextHelper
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

        // Since normalizedTerm is lowercase ASCII without diacritics, a pure-ASCII value
        // that didn't match OrdinalIgnoreCase can never match after FormD normalization.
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
