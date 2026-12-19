using System.Globalization;
using System.Text;
using Construction.Kernel;

namespace Construction.Planning.Core.Application.Schedules;

public sealed record ScheduleCsvRow(
    string WbsCode,
    string ActivityCode,
    string Name,
    string Type,
    int DurationDays,
    Guid? WorkPackageId,
    Guid? ZoneId,
    string? ParentWbs,
    decimal? PlannedQuantity,
    string? UnitCode,
    DateOnly? PlannedStart,
    DateOnly? PlannedFinish);

/// <summary>Parses the CSV import format for schedule activities.</summary>
public static class ScheduleCsvParser
{
    private const int MaxRows = 1000;

    public static IReadOnlyList<ScheduleCsvRow> Parse(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            throw Invalid();
        var records = ParseCsv(csv);
        if (records.Count < 2)
            throw Invalid();
        var headers = records[0].Select(header => header.Trim().ToLowerInvariant()).ToArray();
        var wbsColumn = Column(headers, "wbscode");
        var codeColumn = Column(headers, "activitycode");
        var nameColumn = Column(headers, "name", "nameen");
        var typeColumn = Column(headers, "type");
        var durationColumn = Column(headers, "durationdays");
        var workPackageColumn = OptionalColumn(headers, "workpackageid");
        var zoneColumn = OptionalColumn(headers, "zoneid");
        var parentColumn = OptionalColumn(headers, "parentwbs");
        var quantityColumn = OptionalColumn(headers, "plannedquantity");
        var unitColumn = OptionalColumn(headers, "unitcode");
        var startColumn = OptionalColumn(headers, "plannedstart");
        var finishColumn = OptionalColumn(headers, "plannedfinish");

        var rows = new List<ScheduleCsvRow>();
        for (var index = 1; index < records.Count; index++)
        {
            var record = records[index];
            if (record.All(string.IsNullOrWhiteSpace))
                continue;
            if (rows.Count >= MaxRows)
                throw Invalid();
            var wbs = Cell(record, wbsColumn)?.Trim();
            var code = Cell(record, codeColumn)?.Trim();
            var name = Cell(record, nameColumn)?.Trim();
            var type = Cell(record, typeColumn)?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(wbs) || string.IsNullOrWhiteSpace(code) ||
                string.IsNullOrWhiteSpace(name) ||
                type is not ("task" or "milestone" or "summary"))
                throw Invalid();
            if (!int.TryParse(Cell(record, durationColumn), NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var duration) || duration < 0)
                throw Invalid();
            rows.Add(new ScheduleCsvRow(
                wbs,
                code,
                name,
                type,
                duration,
                ParseGuid(Cell(record, workPackageColumn)),
                ParseGuid(Cell(record, zoneColumn)),
                NullIfEmpty(Cell(record, parentColumn)),
                ParseDecimal(Cell(record, quantityColumn)),
                NullIfEmpty(Cell(record, unitColumn)),
                ParseDate(Cell(record, startColumn)),
                ParseDate(Cell(record, finishColumn))));
        }
        if (rows.Count == 0) throw Invalid();
        return rows;
    }

    private static int Column(string[] headers, params string[] accepted)
    {
        var index = OptionalColumn(headers, accepted);
        return index >= 0 ? index : throw Invalid();
    }

    private static int OptionalColumn(string[] headers, params string[] accepted)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            if (accepted.Contains(headers[i], StringComparer.Ordinal))
                return i;
        }
        return -1;
    }

    private static string? Cell(string[] record, int index) =>
        index >= 0 && index < record.Length ? record[index] : null;

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Guid? ParseGuid(string? value)
    {
        var text = NullIfEmpty(value);
        if (text is null) return null;
        if (!Guid.TryParse(text, out var parsed) || parsed == Guid.Empty) throw Invalid();
        return parsed;
    }

    private static decimal? ParseDecimal(string? value)
    {
        var text = NullIfEmpty(value);
        if (text is null) return null;
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            throw Invalid();
        return parsed;
    }

    private static DateOnly? ParseDate(string? value)
    {
        var text = NullIfEmpty(value);
        if (text is null) return null;
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsed))
            throw Invalid();
        return parsed;
    }

    private static List<string[]> ParseCsv(string text)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else inQuotes = false;
                }
                else current.Append(ch);
                continue;
            }
            if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                fields.Add(current.ToString());
                current.Clear();
                if (fields.Count > 1 || !string.IsNullOrWhiteSpace(fields[0]))
                    rows.Add(fields.ToArray());
                fields.Clear();
            }
            else current.Append(ch);
        }
        if (inQuotes) throw Invalid();
        if (current.Length > 0 || fields.Count > 0)
        {
            fields.Add(current.ToString());
            if (fields.Count > 1 || !string.IsNullOrWhiteSpace(fields[0]))
                rows.Add(fields.ToArray());
        }
        return rows;
    }

    private static DomainRuleViolation Invalid() => new("planning.schedule_import_invalid");
}
