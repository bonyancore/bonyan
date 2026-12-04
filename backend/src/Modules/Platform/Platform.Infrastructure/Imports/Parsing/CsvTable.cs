using System.Text;

namespace Construction.Platform.Infrastructure.Imports.Parsing;

/// <summary>
/// CSV reader: UTF-8 (BOM aware), UTF-16 with a BOM, and Windows-1256 when the bytes are not valid
/// UTF-8 (BR-PLT-125 files in the region are still exported as 1256). Delimiter detection covers the
/// comma, the semicolon and the tab; quoted fields may contain the delimiter, doubled quotes and
/// newlines. Nothing is written to disk and every cell is length-capped.
/// </summary>
public static class CsvTable
{
    /// <summary>Windows-1256 high half, so no code-pages package is needed for the detection path.</summary>
    private const string Cp1256High =
        "\u20AC\u067E\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0679\u2039\u0152\u0686\u0698\u0688\u06AF\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u06A9\u2122\u0691\u203A\u0153\u200C\u200D\u06BA\u00A0\u060C\u00A2\u00A3\u00A4\u00A5\u00A6\u00A7\u00A8\u00A9\u06BE\u00AB\u00AC\u00AD\u00AE\u00AF\u00B0\u00B1\u00B2\u00B3\u00B4\u00B5\u00B6\u00B7\u00B8\u00B9\u061B\u00BB\u00BC\u00BD\u00BE\u061F\u06C1\u0621\u0622\u0623\u0624\u0625\u0626\u0627\u0628\u0629\u062A\u062B\u062C\u062D\u062E\u062F\u0630\u0631\u0632\u0633\u0634\u0635\u0636\u00D7\u0637\u0638\u0639\u063A\u0640\u0641\u0642\u0643\u00E0\u0644\u00E2\u0645\u0646\u0647\u0648\u00E7\u00E8\u00E9\u00EA\u00EB\u0649\u064A\u00EE\u00EF\u064B\u064C\u064D\u064E\u00F4\u064F\u0650\u00F7\u0651\u00F9\u0652\u00FB\u00FC\u200E\u200F\u06D2";

    public static async Task<CsvRows> ReadAsync(
        Stream content,
        ImportLimits limits,
        int maxRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();

        var (text, encodingWarning) = Decode(bytes);
        var delimiter = DetectDelimiter(text);
        var records = Parse(text, delimiter, limits, maxRows, cancellationToken);

        var warnings = new List<string>();
        if (encodingWarning is not null)
        {
            warnings.Add(encodingWarning);
        }

        return new CsvRows(records, warnings);
    }

    public static (string Text, string? Warning) Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), null);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), null);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), null);
        }

        try
        {
            var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return (strict.GetString(bytes), null);
        }
        catch (DecoderFallbackException)
        {
            var builder = new StringBuilder(bytes.Length);
            foreach (var b in bytes)
            {
                builder.Append(b < 0x80 ? (char)b : Cp1256High[b - 0x80]);
            }

            return (builder.ToString(), "import.encoding_windows_1256");
        }
    }

    /// <summary>Counts the candidates in the first logical line, ignoring quoted sections.</summary>
    public static char DetectDelimiter(string text)
    {
        char[] candidates = [',', ';', '\t'];
        var counts = new Dictionary<char, int> { [','] = 0, [';'] = 0, ['\t'] = 0 };
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (!inQuotes && (ch == '\n' || ch == '\r'))
            {
                break;
            }

            if (!inQuotes && counts.TryGetValue(ch, out var counted))
            {
                counts[ch] = counted + 1;
            }
        }

        var best = ',';
        foreach (var candidate in candidates)
        {
            if (counts[candidate] > counts[best])
            {
                best = candidate;
            }
        }

        return best;
    }

    private static List<CsvRow> Parse(
        string text,
        char delimiter,
        ImportLimits limits,
        int maxRows,
        CancellationToken cancellationToken)
    {
        var rows = new List<CsvRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var rowNumber = 1;

        void EndCell()
        {
            var value = cell.ToString();
            cells.Add(value.Length > limits.MaxCellLength ? value[..limits.MaxCellLength] : value);
            cell.Clear();
        }

        void EndRow()
        {
            EndCell();

            if (cells.Count > limits.MaxColumns)
            {
                throw new ImportFileRejectedException(
                    "platform.file_type_blocked", "The file has more columns than the import allows.");
            }

            if (cells.Any(value => !string.IsNullOrWhiteSpace(value)))
            {
                rows.Add(new CsvRow(rowNumber, cells.ToArray()));

                if (rows.Count > maxRows)
                {
                    throw new ImportFileRejectedException(
                        "platform.import_too_many_rows", "The file has more rows than this import allows.");
                }
            }

            cells.Clear();
            rowNumber++;
        }

        for (var i = 0; i < text.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }

                    continue;
                }

                cell.Append(ch);
                continue;
            }

            if (ch == '"' && cell.Length == 0)
            {
                inQuotes = true;
                continue;
            }

            if (ch == delimiter)
            {
                EndCell();
                continue;
            }

            if (ch == '\r')
            {
                EndRow();
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                continue;
            }

            if (ch == '\n')
            {
                EndRow();
                continue;
            }

            cell.Append(ch);
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            EndRow();
        }

        return rows;
    }
}

public sealed record CsvRow(int RowNo, IReadOnlyList<string> Cells);

public sealed record CsvRows(IReadOnlyList<CsvRow> Rows, IReadOnlyList<string> Warnings);
