using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Construction.Core.Core.Domain.Parties;

namespace Construction.Core.Infrastructure.Application;

/// <summary>The §3.5 normalisation rules (plan §9 note 2): simple on purpose, deterministic, shared by create/update/duplicate detection.</summary>
internal static class PartyNormalization
{
    private static readonly Regex LegalSuffixes = new(
        @"(شركة|للتوريدات|\bco\b|\bltd\b|\blimited\b|\bcompany\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>lowercase, special characters removed, Arabic-Indic digits converted, legal suffixes removed.</summary>
    public static string Name(string value)
    {
        var b = new StringBuilder();
        foreach (var c in value.Trim().ToLowerInvariant())
        {
            var d = CharUnicodeInfo.GetDecimalDigitValue(c);
            b.Append(d >= 0 ? (char)('0' + d) : c);
        }

        var text = Regex.Replace(b.ToString(), @"[\p{P}\p{S}]", " ");
        text = LegalSuffixes.Replace(text, " ");
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Digits only for the numeric registers; letters+digits (upper-case) for union / other.</summary>
    public static string Identifier(IdentifierType type, string value)
    {
        var digitsOnly = type is not (IdentifierType.ContractorUnion or IdentifierType.Other);
        var b = new StringBuilder();
        foreach (var c in value.Trim().ToUpperInvariant())
        {
            var d = CharUnicodeInfo.GetDecimalDigitValue(c);
            if (d >= 0) b.Append((char)('0' + d));
            else if (!digitsOnly && char.IsLetter(c)) b.Append(c);
        }
        return b.ToString();
    }
}
