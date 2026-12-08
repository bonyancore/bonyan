using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>
/// Text normalisation shared by <c>search_text</c> and alias matching (BR-COR-35):
/// lower-case, Arabic-Indic digits to ASCII, diacritics and tatweel removed, alef/ya/ta-marbuta
/// variants unified, punctuation turned into spaces, whitespace collapsed.
/// </summary>
public static partial class MaterialNormalization
{
    [GeneratedRegex(@"[\p{P}\p{S}]")]
    private static partial Regex Punctuation();

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Trim().ToLowerInvariant())
        {
            var digit = CharUnicodeInfo.GetDecimalDigitValue(c);
            if (digit >= 0)
            {
                builder.Append((char)('0' + digit));
                continue;
            }

            switch (c)
            {
                case 'ـ': // tatweel
                    continue;
                case 'أ' or 'إ' or 'آ' or 'ٱ':
                    builder.Append('ا');
                    continue;
                case 'ى':
                    builder.Append('ي');
                    continue;
                case 'ة':
                    builder.Append('ه');
                    continue;
            }

            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue; // tashkeel

            builder.Append(c);
        }

        var text = Punctuation().Replace(builder.ToString(), " ");
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>normalise(name_ar + name_en + spec_text_ar + spec_text_en)</summary>
    public static string BuildSearchText(string nameAr, string nameEn, string? specTextAr, string? specTextEn) =>
        Normalize($"{nameAr} {nameEn} {specTextAr} {specTextEn}");
}
