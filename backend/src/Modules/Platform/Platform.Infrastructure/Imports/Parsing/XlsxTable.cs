using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Construction.Platform.Infrastructure.Imports.Parsing;

/// <summary>
/// First-sheet reader for <c>.xlsx</c> built only on <see cref="ZipArchive"/> and <see cref="XmlReader"/>
/// (no new package). Formulas are never evaluated: the cached value is used and the row is flagged
/// <c>import.formula_ignored</c>. Every limit in <see cref="ImportLimits"/> is enforced while streaming,
/// and DTDs, external entities and external relationships are refused (plan §5.4 S01–S03).
/// </summary>
public static class XlsxTable
{
    private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipsNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static bool LooksLikeXlsx(ReadOnlySpan<byte> header) =>
        header.Length >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;

    public static async Task<SheetRows> ReadFirstSheetAsync(
        Stream content,
        ImportLimits limits,
        int maxRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        using var archive = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
        EnforceEntries(archive, limits);

        var sharedStrings = await ReadSharedStringsAsync(archive, limits, cancellationToken)
            .ConfigureAwait(false);
        var (sheetPath, date1904) = await LocateFirstSheetAsync(archive, limits, cancellationToken)
            .ConfigureAwait(false);

        var entry = archive.GetEntry(sheetPath)
            ?? throw new ImportFileRejectedException(
                "platform.file_type_blocked", "The workbook has no readable first sheet.");

        await using var sheetStream = entry.Open();
        return await ReadSheetAsync(sheetStream, sharedStrings, date1904, limits, maxRows, cancellationToken)
            .ConfigureAwait(false);
    }

    private static void EnforceEntries(ZipArchive archive, ImportLimits limits)
    {
        if (archive.Entries.Count > limits.MaxEntries)
        {
            throw new ImportFileRejectedException(
                "platform.file_type_blocked", "The workbook has too many parts.");
        }

        long total = 0;
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
            {
                throw new ImportFileRejectedException(
                    "platform.file_type_blocked", "Macro-enabled workbooks are not accepted.");
            }

            var name = entry.FullName.Replace('\\', '/');
            if (name.Contains("externalLink", StringComparison.OrdinalIgnoreCase)
                || name.Contains("externalReferences", StringComparison.OrdinalIgnoreCase))
            {
                throw new ImportFileRejectedException(
                    "platform.file_type_blocked", "External workbook links are not accepted.");
            }

            total += entry.Length;
            if (total > limits.MaxUncompressedBytes)
            {
                throw new ImportFileRejectedException(
                    "platform.file_type_blocked", "The workbook expands beyond the allowed size.");
            }

            if (entry.CompressedLength > 0
                && entry.Length / (double)entry.CompressedLength > limits.MaxEntryRatio
                && entry.Length > 1024 * 1024)
            {
                throw new ImportFileRejectedException(
                    "platform.file_type_blocked", "The workbook expands beyond the allowed ratio.");
            }
        }
    }

    private static async Task<List<string>> ReadSharedStringsAsync(
        ZipArchive archive,
        ImportLimits limits,
        CancellationToken cancellationToken)
    {
        var strings = new List<string>();
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return strings;
        }

        await using var stream = entry.Open();
        using var reader = CreateXmlReader(stream);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "si")
            {
                continue;
            }

            var text = ReadTextRuns(reader);
            strings.Add(text.Length > limits.MaxCellLength ? text[..limits.MaxCellLength] : text);

            if (strings.Count > limits.DefaultMaxRows * 2)
            {
                throw new ImportFileRejectedException(
                    "platform.import_too_many_rows", "The workbook has too many shared strings.");
            }
        }

        return strings;
    }

    private static async Task<(string Path, bool Date1904)> LocateFirstSheetAsync(
        ZipArchive archive,
        ImportLimits limits,
        CancellationToken cancellationToken)
    {
        var workbook = archive.GetEntry("xl/workbook.xml")
            ?? throw new ImportFileRejectedException(
                "platform.file_type_blocked", "The file is not a readable workbook.");

        string? relationId = null;
        var date1904 = false;

        await using (var stream = workbook.Open())
        {
            using var reader = CreateXmlReader(stream);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.LocalName == "workbookPr")
                {
                    var flag = reader.GetAttribute("date1904");
                    date1904 = flag is "1" or "true";
                }
                else if (reader.LocalName == "sheet" && relationId is null)
                {
                    relationId = reader.GetAttribute("id", RelationshipsNs);
                }
            }
        }

        var target = "xl/worksheets/sheet1.xml";

        if (!string.IsNullOrWhiteSpace(relationId))
        {
            var rels = archive.GetEntry("xl/_rels/workbook.xml.rels");
            if (rels is not null)
            {
                await using var stream = rels.Open();
                using var reader = CreateXmlReader(stream);
                while (await reader.ReadAsync().ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (reader.NodeType == XmlNodeType.Element
                        && reader.LocalName == "Relationship"
                        && string.Equals(reader.GetAttribute("Id"), relationId, StringComparison.Ordinal))
                    {
                        var path = reader.GetAttribute("Target");
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            target = path.StartsWith('/') ? path[1..] : "xl/" + path;
                        }

                        break;
                    }
                }
            }
        }

        _ = limits;
        return (target, date1904);
    }

    private static async Task<SheetRows> ReadSheetAsync(
        Stream stream,
        IReadOnlyList<string> sharedStrings,
        bool date1904,
        ImportLimits limits,
        int maxRows,
        CancellationToken cancellationToken)
    {
        var rows = new List<SheetRow>();
        var warnings = new List<string>();
        var formulaSeen = false;

        using var reader = CreateXmlReader(stream);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "row")
            {
                continue;
            }

            var rowNumber = ParseRowNumber(reader.GetAttribute("r"), rows.Count + 1);

            // The declared dimension is untrusted (plan §5.4 S01); stop on the real row count.
            if (rows.Count > maxRows)
            {
                throw new ImportFileRejectedException(
                    "platform.import_too_many_rows", "The file has more rows than this import allows.");
            }

            using var sub = reader.ReadSubtree();
            var (cells, hasFormula) = await ReadRowAsync(sub, sharedStrings, limits, cancellationToken)
                .ConfigureAwait(false);

            formulaSeen |= hasFormula;

            if (cells.Count == 0)
            {
                continue;
            }

            rows.Add(new SheetRow(rowNumber, cells, hasFormula));
        }

        if (formulaSeen)
        {
            warnings.Add("import.formula_ignored");
        }

        return new SheetRows(rows, warnings, date1904);
    }

    private static async Task<(Dictionary<int, string> Cells, bool HasFormula)> ReadRowAsync(
        XmlReader reader,
        IReadOnlyList<string> sharedStrings,
        ImportLimits limits,
        CancellationToken cancellationToken)
    {
        var cells = new SortedDictionary<int, string>();
        var hasFormula = false;
        var nextIndex = 0;

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
            {
                continue;
            }

            var reference = reader.GetAttribute("r");
            var index = reference is null ? nextIndex : ColumnIndex(reference);
            nextIndex = index + 1;

            if (index >= limits.MaxColumns)
            {
                continue;
            }

            var type = reader.GetAttribute("t");
            var value = string.Empty;
            var formula = false;

            using (var cellReader = reader.ReadSubtree())
            {
                while (await cellReader.ReadAsync().ConfigureAwait(false))
                {
                    if (cellReader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    switch (cellReader.LocalName)
                    {
                        case "f":
                            formula = true;
                            break;
                        case "v":
                            value = await cellReader.ReadElementContentAsStringAsync()
                                .ConfigureAwait(false);
                            break;
                        case "t":
                            value = await cellReader.ReadElementContentAsStringAsync()
                                .ConfigureAwait(false);
                            break;
                    }
                }
            }

            hasFormula |= formula;

            if (string.Equals(type, "s", StringComparison.Ordinal)
                && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sharedIndex)
                && sharedIndex >= 0
                && sharedIndex < sharedStrings.Count)
            {
                value = sharedStrings[sharedIndex];
            }

            if (value.Length > limits.MaxCellLength)
            {
                value = value[..limits.MaxCellLength];
            }

            cells[index] = value;
        }

        return (new Dictionary<int, string>(cells), hasFormula);
    }

    private static string ReadTextRuns(XmlReader reader)
    {
        var builder = new StringBuilder();
        using var sub = reader.ReadSubtree();
        while (sub.Read())
        {
            if (sub.NodeType == XmlNodeType.Element && sub.LocalName == "t")
            {
                builder.Append(sub.ReadElementContentAsString());
            }
        }

        return builder.ToString();
    }

    /// <summary>"B12" → 1 (zero-based column index).</summary>
    private static int ColumnIndex(string reference)
    {
        var index = 0;
        foreach (var ch in reference)
        {
            if (ch is >= 'A' and <= 'Z')
            {
                index = (index * 26) + (ch - 'A' + 1);
            }
            else if (ch is >= 'a' and <= 'z')
            {
                index = (index * 26) + (ch - 'a' + 1);
            }
            else
            {
                break;
            }
        }

        return Math.Max(index - 1, 0);
    }

    private static int ParseRowNumber(string? declared, int fallback) =>
        int.TryParse(declared, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : fallback;

    private static XmlReader CreateXmlReader(Stream stream) =>
        XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 1_024,
            MaxCharactersInDocument = 64L * 1024 * 1024,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            CloseInput = false,
            Async = true
        });
}

public sealed record SheetRow(int RowNo, IReadOnlyDictionary<int, string> Cells, bool FormulaIgnored);

public sealed record SheetRows(IReadOnlyList<SheetRow> Rows, IReadOnlyList<string> Warnings, bool Date1904);
