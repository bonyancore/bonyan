using System.Globalization;
using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Infrastructure.Application;

internal sealed record ParsedBankStatementLine(
    int LineNumber,
    DateOnly TransactionDate,
    string Description,
    string? Reference,
    decimal Amount);

/// <summary>
/// CSH-212 practical CSV parser. Accepts either a signed <c>amount</c> column or separate
/// <c>debit</c>/<c>credit</c> columns. Dates accept ISO yyyy-MM-dd first, then common slash forms.
/// </summary>
internal static class BankStatementCsvParser
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "d/M/yyyy"
    ];

    public static Result<IReadOnlyList<ParsedBankStatementLine>> Parse(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return Invalid("The CSV content is empty.");
        }

        var normalized = csv.TrimStart('\uFEFF');
        var rawLines = normalized.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        var rows = new List<(int LineNumber, string[] Fields)>();
        for (var i = 0; i < rawLines.Length; i++)
        {
            var raw = rawLines[i];
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            try
            {
                rows.Add((i + 1, ParseRow(raw)));
            }
            catch (FormatException ex)
            {
                return Invalid($"Line {i + 1}: {ex.Message}");
            }
        }

        if (rows.Count < 2)
        {
            return Invalid("The CSV must contain a header and at least one statement line.");
        }

        var header = rows[0].Fields
            .Select((value, index) => (Name: value.Trim().TrimStart('\uFEFF').ToLowerInvariant(), Index: index))
            .Where(x => x.Name.Length > 0)
            .GroupBy(x => x.Name)
            .ToDictionary(g => g.Key, g => g.First().Index, StringComparer.OrdinalIgnoreCase);

        if (!header.ContainsKey("date"))
        {
            return Invalid("The CSV header must contain a 'date' column.");
        }

        if (!header.ContainsKey("description"))
        {
            return Invalid("The CSV header must contain a 'description' column.");
        }

        var hasAmount = header.ContainsKey("amount");
        var hasDebit = header.ContainsKey("debit");
        var hasCredit = header.ContainsKey("credit");
        if (!hasAmount && !hasDebit && !hasCredit)
        {
            return Invalid("The CSV header must contain 'amount' or 'debit'/'credit' columns.");
        }

        var result = new List<ParsedBankStatementLine>();
        foreach (var (lineNumber, fields) in rows.Skip(1))
        {
            var dateText = Value(fields, header, "date");
            if (!TryParseDate(dateText, out var transactionDate))
            {
                return Invalid($"Line {lineNumber}: date '{dateText}' is not valid.");
            }

            var description = Value(fields, header, "description");
            if (string.IsNullOrWhiteSpace(description))
            {
                return Invalid($"Line {lineNumber}: description is required.");
            }

            var reference = Value(fields, header, "reference");
            decimal amount;
            if (hasAmount)
            {
                var amountText = Value(fields, header, "amount");
                if (!TryParseAmount(amountText, out amount))
                {
                    return Invalid($"Line {lineNumber}: amount '{amountText}' is not valid.");
                }
            }
            else
            {
                if (!TryParseOptionalAmount(Value(fields, header, "debit"), out var debit) ||
                    !TryParseOptionalAmount(Value(fields, header, "credit"), out var credit))
                {
                    return Invalid($"Line {lineNumber}: debit/credit amounts are not valid.");
                }

                amount = credit - debit;
            }

            if (amount == 0m)
            {
                return Invalid($"Line {lineNumber}: amount cannot be zero.");
            }

            result.Add(new ParsedBankStatementLine(
                lineNumber,
                transactionDate,
                description.Trim(),
                string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
                decimal.Round(amount, 4, MidpointRounding.AwayFromZero)));
        }

        return Result.Success<IReadOnlyList<ParsedBankStatementLine>>(result);
    }

    private static string Value(string[] fields, Dictionary<string, int> header, string name) =>
        header.TryGetValue(name, out var index) && index < fields.Length ? fields[index].Trim() : string.Empty;

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryParseAmount(string value, out decimal amount) =>
        decimal.TryParse(
            value,
            NumberStyles.Number | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out amount);

    private static bool TryParseOptionalAmount(string value, out decimal amount)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            amount = 0m;
            return true;
        }

        return TryParseAmount(value, out amount);
    }

    private static string[] ParseRow(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    current.Append(ch);
                }
                continue;
            }

            switch (ch)
            {
                case '"':
                    quoted = true;
                    break;
                case ',':
                    fields.Add(current.ToString());
                    current.Clear();
                    break;
                default:
                    current.Append(ch);
                    break;
            }
        }

        if (quoted)
        {
            throw new FormatException("Unclosed quoted field.");
        }

        fields.Add(current.ToString());
        return fields.ToArray();
    }

    private static Result<IReadOnlyList<ParsedBankStatementLine>> Invalid(string message) =>
        Result.Failure<IReadOnlyList<ParsedBankStatementLine>>(
            Error.Validation(CashErrorCodes.BankStatementInvalidCsv, message));
}
