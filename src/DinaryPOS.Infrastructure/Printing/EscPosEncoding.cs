using System.Globalization;
using System.Text;

namespace DinaryPOS.Infrastructure.Printing;

/// <summary>
/// Deterministic CP850 (Multilingual Latin-1) encoder for ESC/POS thermal printers,
/// supporting Mexican Spanish characters without requiring external code page packages.
/// </summary>
internal static class EscPosEncoding
{
    public const byte CodePagePc850 = 2; // ESC t 2

    private static readonly Dictionary<char, byte> Cp850Map = new()
    {
        ['Ç'] = 0x80,
        ['ü'] = 0x81,
        ['é'] = 0x82,
        ['â'] = 0x83,
        ['ä'] = 0x84,
        ['à'] = 0x85,
        ['ç'] = 0x87,
        ['ê'] = 0x88,
        ['ë'] = 0x89,
        ['è'] = 0x8A,
        ['ï'] = 0x8B,
        ['î'] = 0x8C,
        ['ì'] = 0x8D,
        ['Ä'] = 0x8E,
        ['É'] = 0x90,
        ['ô'] = 0x93,
        ['ö'] = 0x94,
        ['ò'] = 0x95,
        ['û'] = 0x96,
        ['ù'] = 0x97,
        ['Ö'] = 0x99,
        ['Ü'] = 0x9A,
        ['á'] = 0xA0,
        ['í'] = 0xA1,
        ['ó'] = 0xA2,
        ['ú'] = 0xA3,
        ['ñ'] = 0xA4,
        ['Ñ'] = 0xA5,
        ['ª'] = 0xA6,
        ['º'] = 0xA7,
        ['¿'] = 0xA8,
        ['¡'] = 0xAD,
        ['«'] = 0xAE,
        ['»'] = 0xAF,
        ['Á'] = 0xB5,
        ['Â'] = 0xB6,
        ['À'] = 0xB7,
        ['Í'] = 0xD6,
        ['Ó'] = 0xE0,
        ['Ô'] = 0xE2,
        ['Ò'] = 0xE3,
        ['Ú'] = 0xE9,
        ['Û'] = 0xEA,
        ['Ù'] = 0xEB,
        ['°'] = 0xF8,
        ['·'] = 0xFA,
        ['—'] = (byte)'-',
        ['–'] = (byte)'-',
        ['“'] = (byte)'"',
        ['”'] = (byte)'"',
        ['‘'] = (byte)'\'',
        ['’'] = (byte)'\'',
        ['×'] = (byte)'x',
    };

    public static byte[] GetBytes(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var result = new List<byte>(text.Length);
        foreach (var ch in text)
        {
            if (ch is >= '\x20' and <= '\x7E' || ch == '\n' || ch == '\r')
            {
                result.Add((byte)ch);
            }
            else if (Cp850Map.TryGetValue(ch, out var mapped))
            {
                result.Add(mapped);
            }
            else
            {
                result.Add(FallbackAscii(ch));
            }
        }

        return [.. result];
    }

    private static byte FallbackAscii(char ch)
    {
        var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
                c is >= '\x20' and <= '\x7E')
            {
                return (byte)c;
            }
        }

        return (byte)'?';
    }
}
