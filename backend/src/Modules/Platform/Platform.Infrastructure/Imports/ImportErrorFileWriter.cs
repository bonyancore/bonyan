using System.Globalization;
using System.IO.Compression;
using System.Text;
using Construction.Platform.Contracts;

namespace Construction.Platform.Infrastructure.Imports;

/// <summary>
/// Builds the downloadable Arabic error workbook (spec 01 §7.8 <c>GET /imports/{id}/error-file</c>).
/// A minimal one-sheet xlsx is written by hand: no package, no templates. Every cell that starts with a
/// formula trigger is prefixed with an apostrophe so the file cannot execute anything in Excel (S04).
/// </summary>
public static class ImportErrorFileWriter
{
    private static readonly char[] Risky = ['=', '+', '-', '@', '\t', '\r'];

    public static byte[] Build(string batchNumber, IReadOnlyList<ImportRowErrorDto> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);

            Write(archive, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);

            Write(archive, "xl/workbook.xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="أخطاء الاستيراد" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);

            Write(archive, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);

            Write(archive, "xl/worksheets/sheet1.xml", BuildSheet(batchNumber, errors));
        }

        return buffer.ToArray();
    }

    private static string BuildSheet(string batchNumber, IReadOnlyList<ImportRowErrorDto> errors)
    {
        var sheet = new StringBuilder();
        sheet.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sheet.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");

        sheet.Append("""<row r="1">""");
        AppendCell(sheet, "A1", "الدفعة");
        AppendCell(sheet, "B1", "رقم الصف");
        AppendCell(sheet, "C1", "العمود");
        AppendCell(sheet, "D1", "الرسالة");
        sheet.Append("</row>");

        var rowNumber = 2;
        foreach (var error in errors)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{rowNumber}\">");
            AppendCell(sheet, $"A{rowNumber}", batchNumber);
            AppendCell(sheet, $"B{rowNumber}", error.RowNo.ToString(CultureInfo.InvariantCulture));
            AppendCell(sheet, $"C{rowNumber}", error.ColumnKey ?? string.Empty);
            AppendCell(sheet, $"D{rowNumber}", error.MessageAr);
            sheet.Append("</row>");
            rowNumber++;
        }

        sheet.Append("</sheetData></worksheet>");
        return sheet.ToString();
    }

    private static void AppendCell(StringBuilder sheet, string reference, string value)
    {
        var safe = Escape(value);
        sheet.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{safe}</t></is></c>");
    }

    /// <summary>Prefixes a risky leading character and XML-escapes the rest (S04 + a well-formed part).</summary>
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length + 1);
        if (Risky.Contains(value[0]))
        {
            builder.Append('\'');
        }

        foreach (var ch in value)
        {
            builder.Append(ch switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&apos;",
                _ => ch.ToString()
            });
        }

        return builder.ToString();
    }

    private static void Write(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}
