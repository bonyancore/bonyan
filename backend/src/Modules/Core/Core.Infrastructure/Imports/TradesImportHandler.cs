using Construction.Platform.Contracts;
using System.Data.Common;
using Construction.Core.Contracts;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary>
/// <c>core.trades</c> import type (COR-110). A trade may only use units that already exist, because
/// the trade table has a foreign key to <c>core.units</c>.
/// </summary>
internal sealed class TradesImportHandler(CoreDbContext db, ITenantContext tenant, IClock clock)
    : CoreImportHandler(db, tenant, clock)
{
    private static readonly ImportColumn[] ColumnSet =
    [
        new("code", "كود التخصص", "Trade code", ImportColumnType.Text, Required: true, Example: "07"),
        new("nameAr", "الاسم بالعربية", "Arabic name", ImportColumnType.Text, Required: true),
        new("nameEn", "الاسم بالإنجليزية", "English name", ImportColumnType.Text, Required: true),
        new("primaryUnitCode", "الوحدة الأساسية", "Primary unit", ImportColumnType.Text, Required: true, Example: "m2"),
        new("secondaryUnitCode", "الوحدة الثانوية", "Secondary unit", ImportColumnType.Text),
        new("defaultProgressMethod", "طريقة قياس التقدم", "Progress method", ImportColumnType.Text, Example: "quantity"),
        new("isTimeRelated", "مرتبط بالزمن", "Time related", ImportColumnType.Boolean),
        new("isOptional", "اختياري", "Optional", ImportColumnType.Boolean),
        new("typicalMeasureText", "وحدة القياس الوصفية", "Typical measure", ImportColumnType.Text),
        new("sortOrder", "الترتيب", "Sort order", ImportColumnType.WholeNumber)
    ];

    public override string Code => "core.trades";

    public override string PermissionCode => CorePermissions.TradeImport;

    public override string NameAr => "التخصصات";

    public override string NameEn => "Trades";

    public override IReadOnlyList<ImportColumn> Columns => ColumnSet;

    protected override async Task ValidateRowsAsync(
        CoreDbContext context,
        IReadOnlyList<ImportRowInput> rows,
        List<ImportValidationIssue> issues,
        CancellationToken ct)
    {
        var units = (await context.Units.AsNoTracking()
                .Select(u => u.Code)
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        var taken = (await context.Trades.AsNoTracking()
                .Select(t => t.Code)
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        // Accepted rows of this file are remembered, so two rows cannot share a code.
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var before = issues.Count;
            void Error(string column, string code) =>
                issues.Add(new ImportValidationIssue(row.RowNo, column, code));

            var code = Text(row, "code");
            if (code is null) Error("code", CoreErrorCodes.TradeCodeRequired);
            else if (taken.Contains(code) || seen.Contains(code)) Error("code", CoreErrorCodes.TradeCodeDuplicate);

            foreach (var column in new[] { "nameAr", "nameEn" })
            {
                if (Text(row, column) is null) Error(column, CoreErrorCodes.TradeNameRequired);
            }

            var primary = Text(row, "primaryUnitCode")?.ToLowerInvariant();
            if (primary is null) Error("primaryUnitCode", CoreErrorCodes.TradeUnitRequired);
            else if (!units.Contains(primary)) Error("primaryUnitCode", CoreErrorCodes.TradeUnitUnknown);

            var secondary = Text(row, "secondaryUnitCode")?.ToLowerInvariant();
            if (secondary is not null && (secondary == primary || !units.Contains(secondary)))
                Error("secondaryUnitCode", CoreErrorCodes.TradeUnitUnknown);

            var method = Text(row, "defaultProgressMethod");
            if (method is not null && !TryParseMethod(method))
                Error("defaultProgressMethod", CoreErrorCodes.ProgressMethodInvalid);

            if (Number(row, "sortOrder") is < 0)
                Error("sortOrder", CoreErrorCodes.TradeSortOrderInvalid);

            // A row with an unreadable typed cell is dropped by Platform; later rows must not trust it.
            if (issues.Count == before && !HasUnreadableCell(row) && code is not null)
            {
                seen.Add(code);
            }
        }
    }

    protected override Task<IReadOnlyList<Guid>> WriteRowsAsync(
        CoreDbContext context,
        EfOutboxWriter outbox,
        IReadOnlyList<ImportRowInput> rows,
        ImportContext import,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken ct)
    {
        var ids = new List<Guid>(rows.Count);
        foreach (var row in rows)
        {
            var method = Text(row, "defaultProgressMethod") is { } raw && TryParseMethod(raw, out var parsed)
                ? parsed
                : ProgressMethod.Quantity;

            var trade = Trade.Create(
                Guid.CreateVersion7(),
                import.TenantId,
                Text(row, "code")!,
                Text(row, "nameAr")!,
                Text(row, "nameEn")!,
                Text(row, "primaryUnitCode")!,
                method,
                (int)(Number(row, "sortOrder") ?? 0),
                secondaryUnitCode: Text(row, "secondaryUnitCode"),
                isOptional: Flag(row, "isOptional"),
                isTimeRelated: Flag(row, "isTimeRelated"),
                typicalMeasureText: Text(row, "typicalMeasureText"));

            context.Trades.Add(trade);
            ids.Add(trade.Id);
        }

        return Task.FromResult<IReadOnlyList<Guid>>(ids);
    }

    private static bool TryParseMethod(string value) => TryParseMethod(value, out _);


    private static bool TryParseMethod(string value, out ProgressMethod method)
    {
        try
        {
            method = WorkPackageEnumExtensions.ParseProgressMethod(value);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            method = ProgressMethod.Quantity;
            return false;
        }
    }
}
