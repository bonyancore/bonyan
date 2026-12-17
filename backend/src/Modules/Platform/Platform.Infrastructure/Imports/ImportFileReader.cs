using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Imports.Parsing;

namespace Construction.Platform.Infrastructure.Imports;

/// <summary>
/// Turns an uploaded file into mapped, typed rows (BR-PLT-121/125). The format is decided by the magic
/// bytes, never by the extension or the declared content type, so an <c>.xlsm</c>, an OLE workbook or a
/// disguised executable is refused with <c>platform.file_type_blocked</c> (plan §5.4 S03).
/// </summary>
public sealed class ImportFileReader(ImportLimits? limits = null) : IImportFileReader
{
    private static readonly byte[] OleSignature = [0xD0, 0xCF, 0x11, 0xE0];

    private readonly ImportLimits _limits = limits ?? ImportLimits.Default;

    public async Task<ImportParseResult> ReadAsync(
        Stream content,
        string? contentType,
        string fileName,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<string, string>? explicitMapping,
        int maxRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(columns);

        var (bytes, truncated) = await ReadCappedAsync(content, _limits.MaxCompressedBytes, cancellationToken)
            .ConfigureAwait(false);
        _ = truncated;

        var header = bytes.AsSpan(0, Math.Min(bytes.Length, 8)).ToArray();
        RejectBlockedTypes(header, contentType, fileName);

        using var stream = new MemoryStream(bytes, writable: false);

        // Allow one extra raw row for the header line; BuildFromSheet/BuildFromCsv and ImportService
        // enforce maxRows strictly against data rows.
        var rawRowCap = maxRows == int.MaxValue ? int.MaxValue : maxRows + 1;

        if (XlsxTable.LooksLikeXlsx(header))
        {
            var sheet = await XlsxTable.ReadFirstSheetAsync(stream, _limits, rawRowCap, cancellationToken)
                .ConfigureAwait(false);
            return BuildFromSheet(sheet, columns, explicitMapping, maxRows);
        }

        var csv = await CsvTable.ReadAsync(stream, _limits, rawRowCap, cancellationToken).ConfigureAwait(false);
        return BuildFromCsv(csv, columns, explicitMapping, maxRows);
    }

    private static async Task<(byte[] Bytes, bool Truncated)> ReadCappedAsync(
        Stream content,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;

        while ((read = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new ImportFileRejectedException(
                    "platform.file_too_large", "The file is larger than the import allows.");
            }

            buffer.Write(chunk, 0, read);
        }

        return (buffer.ToArray(), false);
    }

    private static void RejectBlockedTypes(ReadOnlySpan<byte> header, string? contentType, string fileName)
    {
        var name = (fileName ?? string.Empty).Trim().ToLowerInvariant();

        if (name.EndsWith(".xlsm", StringComparison.Ordinal)
            || name.EndsWith(".xlsb", StringComparison.Ordinal)
            || name.EndsWith(".xls", StringComparison.Ordinal))
        {
            throw new ImportFileRejectedException(
                "platform.file_type_blocked", "Only .xlsx and .csv files can be imported.");
        }

        if (header.Length >= 4 && header[..4].SequenceEqual(OleSignature))
        {
            throw new ImportFileRejectedException(
                "platform.file_type_blocked", "Legacy or encrypted Excel files are not accepted.");
        }

        if (contentType is not null
            && (contentType.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("ms-excel", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ImportFileRejectedException(
                "platform.file_type_blocked", "Only .xlsx and .csv files can be imported.");
        }
    }

    private static ImportParseResult BuildFromSheet(
        SheetRows sheet,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<string, string>? explicitMapping,
        int maxRows)
    {
        if (sheet.Rows.Count == 0)
        {
            return Empty(columns, sheet.Warnings);
        }

        var header = sheet.Rows[0];
        var body = sheet.Rows.Skip(1).ToList();

        var headerCells = header.Cells.OrderBy(cell => cell.Key)
            .Select(cell => new HeaderCell(cell.Key, cell.Value))
            .ToList();

        var mapping = DetectMapping(headerCells, columns, explicitMapping);

        var (rows, issues, unmapped) = BuildRows(
            body.Select(row => new RowSource(
                row.RowNo,
                mapping.ToDictionary(
                    pair => pair.Value,
                    pair => (string?)row.Cells.GetValueOrDefault(pair.Key)),
                row.FormulaIgnored)).ToList(),
            columns,
            mapping,
            sheet.Date1904);

        if (body.Count > maxRows)
        {
            throw new ImportFileRejectedException(
                "platform.import_too_many_rows", "The file has more rows than this import allows.");
        }

        return new ImportParseResult(
            rows, ToHeaderMapping(mapping, headerCells), unmapped, body.Count, sheet.Warnings, issues);
    }

    private static ImportParseResult BuildFromCsv(
        CsvRows csv,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<string, string>? explicitMapping,
        int maxRows)
    {
        if (csv.Rows.Count == 0)
        {
            return Empty(columns, csv.Warnings);
        }

        var header = csv.Rows[0];
        var body = csv.Rows.Skip(1).ToList();

        var headerCells = header.Cells.Select((value, index) => new HeaderCell(index, value)).ToList();

        var mapping = DetectMapping(headerCells, columns, explicitMapping);

        var (rows, issues, unmapped) = BuildRows(
            body.Select(row => new RowSource(
                row.RowNo,
                mapping.ToDictionary(
                    pair => pair.Value,
                    pair => (string?)(pair.Key < row.Cells.Count ? row.Cells[pair.Key] : null)),
                false)).ToList(),
            columns,
            mapping,
            date1904: false);

        if (body.Count > maxRows)
        {
            throw new ImportFileRejectedException(
                "platform.import_too_many_rows", "The file has more rows than this import allows.");
        }

        return new ImportParseResult(
            rows, ToHeaderMapping(mapping, headerCells), unmapped, body.Count, csv.Warnings, issues);
    }

    private static ImportParseResult Empty(IReadOnlyList<ImportColumn> columns, IReadOnlyList<string> warnings) =>
        new(
            [],
            new Dictionary<string, string>(StringComparer.Ordinal),
            columns.Where(column => column.Required).Select(column => column.Key).ToList(),
            0,
            warnings,
            []);

    /// <summary>
    /// Auto-detects by normalised header: the destination key maps to the source column index. An
    /// explicit mapping wins and is validated against the real headers.
    /// </summary>
    private static Dictionary<int, string> DetectMapping(
        IReadOnlyList<HeaderCell> headers,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<string, string>? explicitMapping)
    {
        var mapping = new Dictionary<int, string>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        if (explicitMapping is { Count: > 0 })
        {
            foreach (var (key, source) in explicitMapping)
            {
                var column = columns.FirstOrDefault(
                    candidate => string.Equals(candidate.Key, key, StringComparison.Ordinal));
                if (column is null)
                {
                    continue;
                }

                var header = headers.FirstOrDefault(
                    candidate => string.Equals(
                        HeaderNormalizer.Normalize(candidate.Value),
                        HeaderNormalizer.Normalize(source),
                        StringComparison.Ordinal));

                if (header is not null && used.Add(column.Key))
                {
                    mapping[header.Index] = column.Key;
                }
            }

            return mapping;
        }

        foreach (var column in columns)
        {
            foreach (var header in headers.Where(header => !mapping.ContainsKey(header.Index)))
            {
                var matched = HeaderNormalizer.Match(
                    header.Value,
                    [(column.Key, column.AllNames)]);
                if (matched is not null && used.Add(column.Key))
                {
                    mapping[header.Index] = column.Key;
                    break;
                }
            }
        }

        return mapping;
    }

    private static (List<ImportRawRow>, List<ImportValidationIssue>, List<string>) BuildRows(
        IReadOnlyList<RowSource> sources,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<int, string> mapping,
        bool date1904)
    {
        var rows = new List<ImportRawRow>(sources.Count);
        var issues = new List<ImportValidationIssue>();
        var mapped = mapping.Values.ToHashSet(StringComparer.Ordinal);

        foreach (var source in sources)
        {
            var raw = new Dictionary<string, string?>(StringComparer.Ordinal);
            var parsed = new Dictionary<string, object?>(StringComparer.Ordinal);

            foreach (var column in columns)
            {
                var value = source.Cells.TryGetValue(column.Key, out var cell) ? cell : null;
                raw[column.Key] = value;

                if (string.IsNullOrWhiteSpace(value))
                {
                    if (column.Required && mapped.Contains(column.Key))
                    {
                        issues.Add(new ImportValidationIssue(
                            source.RowNo, column.Key, ImportErrorCodes.ValueRequired));
                    }

                    continue;
                }

                switch (column.Type)
                {
                    case ImportColumnType.Text:
                        parsed[column.Key] = value.Trim();
                        break;
                    case ImportColumnType.Number:
                        if (CellValueParser.TryParseDecimal(value, out var number))
                        {
                            parsed[column.Key] = number;
                        }
                        else
                        {
                            issues.Add(new ImportValidationIssue(
                                source.RowNo, column.Key, ImportErrorCodes.NumberUnparseable));
                        }

                        break;
                    case ImportColumnType.WholeNumber:
                        if (CellValueParser.TryParseInt(value, out var integer))
                        {
                            parsed[column.Key] = integer;
                        }
                        else
                        {
                            issues.Add(new ImportValidationIssue(
                                source.RowNo, column.Key, ImportErrorCodes.NumberUnparseable));
                        }

                        break;
                    case ImportColumnType.Boolean:
                        if (CellValueParser.TryParseBool(value, out var flag))
                        {
                            parsed[column.Key] = flag;
                        }
                        else
                        {
                            issues.Add(new ImportValidationIssue(
                                source.RowNo, column.Key, ImportErrorCodes.ValueInvalid));
                        }

                        break;
                    case ImportColumnType.Date:
                        if (CellValueParser.TryParseDate(value, date1904, out var date))
                        {
                            parsed[column.Key] = date;
                        }
                        else
                        {
                            issues.Add(new ImportValidationIssue(
                                source.RowNo, column.Key, ImportErrorCodes.DateUnparseable));
                        }

                        break;
                    case ImportColumnType.Identifier:
                        if (CellValueParser.TryParseGuid(value, out var id))
                        {
                            parsed[column.Key] = id;
                        }
                        else
                        {
                            issues.Add(new ImportValidationIssue(
                                source.RowNo, column.Key, ImportErrorCodes.ValueInvalid));
                        }

                        break;
                }
            }

            if (source.FormulaIgnored)
            {
                issues.Add(new ImportValidationIssue(
                    source.RowNo, null, ImportErrorCodes.FormulaIgnored, ImportSeverity.Warning));
            }

            rows.Add(new ImportRawRow(source.RowNo, raw, parsed, source.FormulaIgnored));
        }

        var unmapped = columns
            .Where(column => column.Required && !mapped.Contains(column.Key))
            .Select(column => column.Key)
            .ToList();

        return (rows, issues, unmapped);
    }

    /// <summary>Public mapping is header-name → column key, so a caller can edit it before commit.</summary>
    private static Dictionary<string, string> ToHeaderMapping(
        IReadOnlyDictionary<int, string> mapping,
        IReadOnlyList<HeaderCell> headers)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (index, key) in mapping)
        {
            var name = headers.FirstOrDefault(cell => cell.Index == index)?.Value;
            if (!string.IsNullOrWhiteSpace(name) && !result.ContainsKey(name.Trim()))
            {
                result[name.Trim()] = key;
            }
        }

        return result;
    }

    private sealed record HeaderCell(int Index, string Value);

    private sealed record RowSource(
        int RowNo,
        IReadOnlyDictionary<string, string?> Cells,
        bool FormulaIgnored);
}
