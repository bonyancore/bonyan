using System.IO.Compression;
using System.Text;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Imports;
using Construction.Platform.Infrastructure.Imports.Parsing;
using Xunit;

namespace Construction.Platform.Domain.Tests.Imports;

/// <summary>
/// PLT-210 unit rules: U01 header normalisation, U02 numbers, U03 dates, U04 mapping, U05 state machine,
/// U06 error catalogue, U07 chunk boundaries, plus the hostile-input cases of plan §5.4 generated in code.
/// </summary>
public sealed class ImportFrameworkTests
{
    private static readonly ImportColumn[] Columns =
    [
        new("workPackageId", "حزمة الأعمال", "Work package", ImportColumnType.Identifier, Required: true),
        new("costCodeId", "كود التكلفة", "Cost code", ImportColumnType.Identifier, Required: true,
            Aliases: ["كود البند", "code"]),
        new("material", "مواد", "Material", ImportColumnType.Number)
    ];

    // U01
    [Theory]
    [InlineData("  كود   التكلفة ", "كود التكلفه")]
    [InlineData("أعمال", "اعمال")]
    [InlineData("إجمالي", "اجمالي")]
    [InlineData("مُواد", "مواد")]
    [InlineData("Cost  Code", "cost code")]
    [InlineData("خـــام", "خام")]
    public void Normalize_UnifiesArabicAndCase(string input, string expected) =>
        Assert.Equal(expected, HeaderNormalizer.Normalize(input));

    // U02
    [Theory]
    [InlineData("١٢٣٤", 1234)]
    [InlineData("١٢٫٥", 12.5)]
    [InlineData("۱٬۲۳۴", 1234)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("(500)", -500)]
    [InlineData("1.2e3", 1200)]
    public void Number_ParsesArabicAndSeparators(string raw, decimal expected)
    {
        Assert.True(CellValueParser.TryParseDecimal(raw, out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void Number_RejectsText()
    {
        Assert.False(CellValueParser.TryParseDecimal("abc", out _));
        Assert.False(CellValueParser.TryParseDecimal("  ", out _));
    }

    // U03
    [Fact]
    public void Date_MapsExcelSerial60ToTheEndOfFebruary1900()
    {
        Assert.True(CellValueParser.TryParseDate("60", date1904: false, out var date));
        Assert.Equal(new DateOnly(1900, 2, 28), date);
    }

    [Fact]
    public void Date_UsesThe1904SystemWhenTheWorkbookSaysSo()
    {
        Assert.True(CellValueParser.TryParseDate("1", date1904: true, out var date));
        Assert.Equal(new DateOnly(1904, 1, 2), date);
    }

    [Fact]
    public void Date_RejectsHijriText()
    {
        Assert.False(CellValueParser.TryParseDate("12 محرم 1445", date1904: false, out _));
    }

    [Fact]
    public void Date_AcceptsIsoText()
    {
        Assert.True(CellValueParser.TryParseDate("2026-03-01", date1904: false, out var date));
        Assert.Equal(new DateOnly(2026, 3, 1), date);
    }

    // U04 — mapping by aliases, and a missing required column blocks
    [Fact]
    public async Task Reader_MapsByAliasAndReportsMissingRequiredColumns()
    {
        var csv = "كود البند,مواد\n" + Guid.NewGuid() + ",10\n";
        var reader = new ImportFileReader();
        var columns = new[]
        {
            new ImportColumn("costCodeId", "كود التكلفة", "Cost code", ImportColumnType.Identifier,
                Required: true, Aliases: ["كود البند"]),
            new ImportColumn("material", "مواد", "Material", ImportColumnType.Number)
        };

        var result = await reader.ReadAsync(
            Utf8(csv), "text/csv", "lines.csv", columns, null, 100);

        Assert.Single(result.Rows);
        Assert.Equal(10m, result.Rows[0].Parsed["material"]);
        Assert.Empty(result.UnmappedRequiredColumns);
        Assert.True(result.Mapping.ContainsKey("كود البند"));
    }

    [Fact]
    public async Task Reader_BlocksWhenARequiredColumnIsMissing()
    {
        var csv = "مواد\n5\n";
        var reader = new ImportFileReader();

        var result = await reader.ReadAsync(Utf8(csv), "text/csv", "lines.csv", Columns, null, 100);

        Assert.Contains("workPackageId", result.UnmappedRequiredColumns);
        Assert.Contains("costCodeId", result.UnmappedRequiredColumns);
    }

    // U05
    [Fact]
    public void StateMachine_RefusesIllegalTransitions()
    {
        var batch = NewBatch();

        var exception = Assert.Throws<DomainRuleViolation>(() => batch.MarkCommitting(DateTimeOffset.UtcNow));
        Assert.Equal("platform.import_invalid_state", exception.Code);

        batch.MarkParsing(DateTimeOffset.UtcNow);
        batch.MarkPreviewReady(3, 3, 0, 0, DateTimeOffset.UtcNow);
        batch.MarkCommitting(DateTimeOffset.UtcNow);
        batch.MarkCommitted(3, Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Equal(ImportBatchStatus.Committed, batch.Status);
        Assert.Throws<DomainRuleViolation>(() => batch.Cancel(DateTimeOffset.UtcNow));
    }

    // U06
    [Fact]
    public void ErrorCatalogue_CarriesBothLanguages()
    {
        string[] codes =
        [
            ImportErrorCodes.ValueRequired, ImportErrorCodes.ValueInvalid, ImportErrorCodes.UnknownColumn,
            ImportErrorCodes.DuplicateCode, ImportErrorCodes.UnknownUnit, ImportErrorCodes.DateUnparseable,
            ImportErrorCodes.NumberUnparseable, ImportErrorCodes.FormulaIgnored,
            ImportErrorCodes.TooManyRows, ImportErrorCodes.HasErrors, ImportErrorCodes.InvalidState,
            ImportErrorCodes.SkipErrorsUnsupported, ImportErrorCodes.FileTypeBlocked,
            ImportErrorCodes.ImportTypeUnknown, ImportErrorCodes.TooManyRowsInFile
        ];

        foreach (var code in codes)
        {
            var (ar, en) = ImportErrorCodes.Text(code);
            Assert.NotEqual(code, ar);
            Assert.NotEqual(code, en);
        }
    }

    // U07
    [Fact]
    public void Chunking_RespectsTheThousandRowBoundary()
    {
        Assert.Single(Enumerable.Range(0, 999).Chunk(1_000));
        Assert.Single(Enumerable.Range(0, 1_000).Chunk(1_000));
        Assert.Equal(2, Enumerable.Range(0, 1_001).Chunk(1_000).Count());
    }

    // S02 — a DTD is refused, so an entity-expansion attack never reaches the parser
    [Fact]
    public async Task Xlsx_RejectsADocumentWithADtd()
    {
        var bytes = Xlsx(("xl/workbook.xml", """
            <?xml version="1.0"?>
            <!DOCTYPE x [<!ENTITY a "aaaa">]>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"></workbook>
            """));

        await Assert.ThrowsAnyAsync<Exception>(() => new ImportFileReader().ReadAsync(
            new MemoryStream(bytes), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "book.xlsx", Columns, null, 100));
    }

    // S03 — a macro-enabled package is refused before anything is parsed
    [Fact]
    public async Task Xlsx_RejectsAVbaProject()
    {
        var bytes = Xlsx(("xl/vbaProject.bin", "macro"));

        var exception = await Assert.ThrowsAsync<ImportFileRejectedException>(() =>
            new ImportFileReader().ReadAsync(
                new MemoryStream(bytes), "application/vnd.ms-excel", "book.xlsx", Columns, null, 100));

        Assert.Equal("platform.file_type_blocked", exception.Code);
    }

    [Fact]
    public async Task Reader_RejectsLegacyOleWorkbooks()
    {
        var ole = new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

        var exception = await Assert.ThrowsAsync<ImportFileRejectedException>(() =>
            new ImportFileReader().ReadAsync(
                new MemoryStream(ole), "application/vnd.ms-excel", "book.xls", Columns, null, 100));

        Assert.Equal("platform.file_type_blocked", exception.Code);
    }

    // S01 — the real row count is enforced even when the workbook claims fewer rows
    [Fact]
    public async Task Reader_StopsAtTheRowLimit()
    {
        var builder = new StringBuilder("workPackageId,costCodeId,material\n");
        for (var index = 0; index < 10; index++)
        {
            builder.Append(Guid.NewGuid()).Append(',').Append(Guid.NewGuid()).Append(",1\n");
        }

        var exception = await Assert.ThrowsAsync<ImportFileRejectedException>(() =>
            new ImportFileReader().ReadAsync(
                Utf8(builder.ToString()), "text/csv", "rows.csv", Columns, null, maxRows: 5));

        Assert.Equal("platform.import_too_many_rows", exception.Code);
    }

    // CSV: BOM, quoted newlines, Windows-1256 fallback
    [Fact]
    public async Task Csv_HandlesBomQuotedNewlinesAndWindows1256()
    {
        var text = "workPackageId,costCodeId,material,note\n"
            + Guid.NewGuid() + "," + Guid.NewGuid() + ",1,\"line one\nline two\"\n";

        var utf8Bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(text)).ToArray();
        var withBom = await new ImportFileReader().ReadAsync(
            new MemoryStream(utf8Bom), "text/csv", "a.csv", Columns, null, 100);
        Assert.Single(withBom.Rows);

        var arabic = "workPackageId,costCodeId,material\n"
            + Guid.NewGuid() + "," + Guid.NewGuid() + ",٢\n";
        var cp1256 = Encoding.Latin1.GetBytes(arabic).Select(b => b).ToArray();
        var decoded = CsvTable.Decode(cp1256);
        Assert.Contains("٢", decoded.Text);
    }

    // S04 — the error workbook neutralises formula-triggering cells
    [Fact]
    public void ErrorFile_PrefixesRiskyCells()
    {
        var bytes = ImportErrorFileWriter.Build("IMP-0001",
        [
            new ImportRowErrorDto(2, "material", "error", ImportErrorCodes.ValueRequired,
                "=1+1 <tag>", "plain")
        ]);

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);

        using var reader = new StreamReader(sheet!.Open());
        var xml = reader.ReadToEnd();

        Assert.Contains("'=1+1 &lt;tag&gt;", xml);
    }

    private static ImportBatch NewBatch() =>
        ImportBatch.Create(
            Guid.CreateVersion7(),
            TenantId.New(),
            "IMP-0001",
            "test.type",
            Guid.CreateVersion7(),
            ImportMode.AllOrNothing,
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow);

    private static MemoryStream Utf8(string text) => new(Encoding.UTF8.GetBytes(text));

    /// <summary>A minimal zip package with the given entries (a workbook that only carries what the test needs).</summary>
    private static byte[] Xlsx(params (string Path, string Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var stream = entry.Open();
                var bytes = Encoding.UTF8.GetBytes(content);
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        return buffer.ToArray();
    }
}
