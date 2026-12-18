using System.Globalization;
using System.Reflection;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Construction.Procurement.Infrastructure.Documents;

/// <summary>
/// Renders the PRC-407 purchase-order PDF in Arabic (right to left) or English. Uses the embedded
/// Amiri font so Arabic glyphs and shaping work on every host.
/// </summary>
public sealed class PurchaseOrderPdfRenderer : IPurchaseOrderPdfRenderer
{
    private static readonly object FontLock = new();
    private static bool _fontsRegistered;

    public PurchaseOrderPdfDocument Render(PurchaseOrderDetails order, string? language)
    {
        ArgumentNullException.ThrowIfNull(order);
        EnsureInitialized();

        var isArabic = IsArabic(language);
        var version = order.Versions.SingleOrDefault(item => item.VersionNo == order.CurrentVersionNo)
            ?? order.Versions.OrderByDescending(item => item.VersionNo).FirstOrDefault()
            ?? throw new InvalidOperationException("The purchase order has no version to render.");

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(style => style.FontFamily("Amiri").FontSize(10));
                page.Content().Element(content =>
                {
                    if (isArabic)
                        content = content.ContentFromRightToLeft();

                    content.Column(column =>
                    {
                        column.Item().Text(isArabic ? "أمر شراء" : "Purchase Order").FontSize(20);
                        column.Item().Text($"{T(isArabic, "رقم الأمر", "PO number")}: {order.PoNumber}");
                        column.Item().Text($"{T(isArabic, "التاريخ", "Order date")}: {version.OrderDate:yyyy-MM-dd}");
                        column.Item().Text($"{T(isArabic, "الحالة", "Status")}: {order.Status}");
                        column.Item().Text($"{T(isArabic, "الإصدار", "Version")}: {version.VersionNo}");
                        column.Item().PaddingTop(8).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(28);
                                columns.RelativeColumn(4);
                                columns.RelativeColumn(1.2f);
                                columns.RelativeColumn(1);
                                columns.RelativeColumn(1.6f);
                                columns.RelativeColumn(1.2f);
                            });

                            table.Header(header =>
                            {
                                foreach (var title in new[]
                                {
                                    "#",
                                    T(isArabic, "الوصف", "Description"),
                                    T(isArabic, "الكمية", "Qty"),
                                    T(isArabic, "الوحدة", "Unit"),
                                    T(isArabic, "سعر الوحدة", "Unit price"),
                                    T(isArabic, "الإجمالي", "Line total")
                                })
                                {
                                    header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(title);
                                }
                            });

                            foreach (var line in version.Lines.OrderBy(item => item.LineNo))
                            {
                                table.Cell().Padding(4).Text(line.LineNo.ToString(CultureInfo.InvariantCulture));
                                table.Cell().Padding(4).Text(line.Description);
                                table.Cell().Padding(4).Text(Number(line.Quantity));
                                table.Cell().Padding(4).Text(line.UnitCode);
                                table.Cell().Padding(4).Text(Number(line.UnitPrice));
                                table.Cell().Padding(4).Text(Number(line.LineAmount));
                            }
                        });

                        column.Item().PaddingTop(10).AlignRight().Column(totals =>
                        {
                            totals.Item().Text($"{T(isArabic, "المجموع الفرعي", "Subtotal")}: {Number(version.SubtotalAmount)} {version.Currency}");
                            totals.Item().Text($"{T(isArabic, "الضريبة", "VAT")}: {Number(version.VatAmount)} {version.Currency}");
                            totals.Item().Text($"{T(isArabic, "الإجمالي", "Total")}: {Number(version.TotalAmount)} {version.Currency}");
                        });
                    });
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span(isArabic ? "صفحة " : "Page ");
                    text.CurrentPageNumber();
                    text.Span(isArabic ? " من " : " of ");
                    text.TotalPages();
                });
            });
        });

        return new PurchaseOrderPdfDocument(document.GeneratePdf(), $"{order.PoNumber}-{(isArabic ? "ar" : "en")}.pdf");
    }

    private static void EnsureInitialized()
    {
        if (_fontsRegistered)
            return;

        lock (FontLock)
        {
            if (_fontsRegistered)
                return;

            QuestPDF.Settings.License = LicenseType.Community;
            var assembly = typeof(PurchaseOrderPdfRenderer).Assembly;
            foreach (var name in new[]
            {
                "Construction.Procurement.Infrastructure.Resources.Amiri-Regular.ttf",
                "Construction.Procurement.Infrastructure.Resources.Amiri-Bold.ttf"
            })
            {
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream is null)
                    throw new InvalidOperationException($"The embedded PDF font '{name}' is missing.");
                FontManager.RegisterFontFromStream(stream);
            }

            _fontsRegistered = true;
        }
    }

    private static bool IsArabic(string? language) =>
        !string.IsNullOrWhiteSpace(language) &&
        (language.StartsWith("ar", StringComparison.OrdinalIgnoreCase) || language.Contains("ar-", StringComparison.OrdinalIgnoreCase));

    private static string T(bool arabic, string ar, string en) => arabic ? ar : en;

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
