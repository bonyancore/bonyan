using System.Globalization;
using System.Text;

namespace Construction.Platform.Infrastructure.Imports.Parsing;

/// <summary>
/// Header and text normalisation for imported files (BR-PLT-121): trim, case-fold, drop tashkeel and
/// tatweel, unify the alef/yeh/teh-marbuta forms, collapse inner whitespace. Arabic headers written
/// with or without diacritics, in either hamza form, must map to the same column.
/// </summary>
public static class HeaderNormalizer
{
    private static readonly char[] Tatweel = ['\u0640'];

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        var lastWasSpace = false;

        foreach (var raw in value.Trim())
        {
            var ch = raw;

            // Diacritics (tashkeel) and tatweel carry no meaning in a header.
            if (ch is >= '\u064B' and <= '\u065F' or >= '\u0670' and <= '\u0670' || Tatweel.Contains(ch))
            {
                continue;
            }

            ch = ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' or 'ئ' or 'ي' => 'ي',
                'ة' => 'ه',
                'ؤ' => 'و',
                'ـ' => ' ',
                _ => ch
            };

            if (char.IsWhiteSpace(ch) || ch is '_' or '-')
            {
                if (!lastWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }

                continue;
            }

            builder.Append(char.ToLowerInvariant(ch));
            lastWasSpace = false;
        }

        return builder.ToString().Trim();
    }

    /// <summary>Matches a header to a column key through the column's key and its aliases.</summary>
    public static string? Match(string header, IEnumerable<(string Key, IReadOnlyList<string> Names)> columns)
    {
        var normalized = Normalize(header);
        if (normalized.Length == 0)
        {
            return null;
        }

        foreach (var (key, names) in columns)
        {
            foreach (var name in names)
            {
                if (string.Equals(Normalize(name), normalized, StringComparison.Ordinal))
                {
                    return key;
                }
            }
        }

        return null;
    }

    public static string Display(string value) => value.Trim();
}

/// <summary>
/// Cell value parsing of BR-PLT-125: Arabic-Indic digits and the Arabic decimal/thousand separators,
/// scientific notation, thousands separators, parentheses negatives and a trailing minus. Gregorian
/// dates come either as ISO text or as an Excel serial; Hijri strings are rejected.
/// </summary>
public static class CellValueParser
{
    private const string ArabicDecimal = "\u066B";
    private const string ArabicThousands = "\u066C";

    public static bool TryParseDecimal(string? raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();

        // Arabic-Indic (٠-٩) and Extended Arabic-Indic (۰-۹) digits become ASCII, then the separators.
        var normalized = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            normalized.Append(ch switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
                '\u066B' => '.',
                // U+066C is the Arabic thousands separator: it is dropped, never a decimal comma.
                '\u066C' => '\0',
                '\u2212' => '-',
                _ => ch
            });
        }

        text = normalized.ToString()
            .Replace("\0", string.Empty)
            .Replace("\u00A0", string.Empty)
            .Trim();

        var negative = false;
        if (text.StartsWith('(') && text.EndsWith(')'))
        {
            negative = true;
            text = text[1..^1];
        }

        if (text.EndsWith('-'))
        {
            negative = !negative;
            text = text[..^1];
        }

        text = text.Replace(" ", string.Empty);

        // A comma is a thousands separator when a dot is the decimal separator; otherwise it may be one.
        if (text.Contains(','))
        {
            var commaIndex = text.LastIndexOf(',');
            var dotIndex = text.LastIndexOf('.');
            if (dotIndex > commaIndex)
            {
                text = text.Replace(",", string.Empty);
            }
            else
            {
                text = text.Replace(".", string.Empty).Replace(',', '.');
            }
        }

        if (!decimal.TryParse(
                text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture,
                out value))
        {
            return false;
        }

        if (negative)
        {
            value = -value;
        }

        return true;
    }

    /// <summary>
    /// An Excel serial date (1900 system, including the non-existent 1900-02-29 at serial 60) or an ISO
    /// <c>yyyy-MM-dd</c>. A Hijri string is not parsed and yields false (BR-PLT-125).
    /// </summary>
    public static bool TryParseDate(string? raw, bool date1904, out DateOnly value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();

        if (TryParseDecimal(text, out var serial) && serial > 0m && serial < 2_958_466m && !text.Contains('-'))
        {
            value = FromSerial(serial, date1904);
            return true;
        }

        if (text.Contains('\u0660') || text.Contains('\u06F0'))
        {
            // Arabic-Indic digits in a date are accepted only in the numeric order.
            var digits = new StringBuilder(text.Length);
            foreach (var ch in text)
            {
                digits.Append(ch switch
                {
                    >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
                    >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
                    _ => ch
                });
            }

            text = digits.ToString();
        }

        string[] formats =
        [
            "yyyy-MM-dd", "yyyy/MM/dd", "yyyy-M-d", "yyyy/M/d", "dd/MM/yyyy", "d/M/yyyy",
            "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ"
        ];

        text = text.Length > 10 && text.Contains('T') ? text[..19] : text;

        return DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
    }

    /// <summary>Serial 60 is the 1900 leap-year bug; the 1904 system starts at 1904-01-01.</summary>
    public static DateOnly FromSerial(decimal serial, bool date1904)
    {
        var days = (int)decimal.Floor(serial);
        var origin = date1904 ? new DateOnly(1904, 1, 1) : new DateOnly(1899, 12, 31);
        var adjusted = days >= 60 && !date1904 ? days - 1 : days;
        return origin.AddDays(adjusted);
    }

    public static bool TryParseBool(string? raw, out bool value)
    {
        value = false;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "true" or "1" or "yes" or "y" or "نعم" or "صح":
                value = true;
                return true;
            case "false" or "0" or "no" or "n" or "لا" or "خطأ":
                value = false;
                return true;
            default:
                return false;
        }
    }

    public static bool TryParseGuid(string? raw, out Guid value)
    {
        value = Guid.Empty;
        return !string.IsNullOrWhiteSpace(raw)
            && Guid.TryParse(raw.Trim(), out value)
            && value != Guid.Empty;
    }

    public static bool TryParseInt(string? raw, out int value)
    {
        value = 0;
        if (!TryParseDecimal(raw, out var number))
        {
            return false;
        }

        if (number != decimal.Truncate(number) || number < int.MinValue || number > int.MaxValue)
        {
            return false;
        }

        value = (int)number;
        return true;
    }
}
