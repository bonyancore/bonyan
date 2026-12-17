using Construction.Platform.Contracts;
using System.Data.Common;
using Construction.Core.Contracts;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary><c>core.units</c> import type. A base unit may be defined by an earlier row of the same file.</summary>
internal sealed class UnitsImportHandler(CoreDbContext db, ITenantContext tenant, IClock clock)
    : CoreImportHandler(db, tenant, clock)
{
    private static readonly ImportColumn[] ColumnSet =
    [
        new("code", "كود الوحدة", "Unit code", ImportColumnType.Text, Required: true, Example: "ton"),
        new("nameAr", "الاسم بالعربية", "Arabic name", ImportColumnType.Text, Required: true),
        new("nameEn", "الاسم بالإنجليزية", "English name", ImportColumnType.Text, Required: true),
        new("dimension", "البعد", "Dimension", ImportColumnType.Text, Required: true, Example: "mass"),
        new("baseUnitCode", "الوحدة الأساسية", "Base unit", ImportColumnType.Text, Example: "kg"),
        new("toBaseFactor", "معامل التحويل", "Factor to base", ImportColumnType.Number, Example: "1000"),
        new("quantityDecimals", "الخانات العشرية", "Quantity decimals", ImportColumnType.WholeNumber),
        new("symbolAr", "الرمز بالعربية", "Arabic symbol", ImportColumnType.Text),
        new("symbolEn", "الرمز بالإنجليزية", "English symbol", ImportColumnType.Text),
        new("sortOrder", "الترتيب", "Sort order", ImportColumnType.WholeNumber)
    ];

    public override string Code => "core.units";

    public override string PermissionCode => CorePermissions.UnitImport;

    public override string NameAr => "وحدات القياس";

    public override string NameEn => "Units of measure";

    public override IReadOnlyList<ImportColumn> Columns => ColumnSet;

    protected override async Task ValidateRowsAsync(
        CoreDbContext context,
        IReadOnlyList<ImportRowInput> rows,
        List<ImportValidationIssue> issues,
        CancellationToken ct)
    {
        // code -> (dimension, own base unit); accepted rows are added as the file is read.
        var known = await context.Units.AsNoTracking()
            .ToDictionaryAsync(u => u.Code, u => (u.Dimension, u.BaseUnitCode), StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var taken = known.Keys.ToHashSet(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var before = issues.Count;
            void Error(string column, string code) =>
                issues.Add(new ImportValidationIssue(row.RowNo, column, code));

            var code = Text(row, "code")?.ToLowerInvariant();
            if (code is null) Error("code", CoreErrorCodes.UnitCodeRequired);
            else if (!taken.Add(code)) Error("code", CoreErrorCodes.UnitCodeDuplicate);

            foreach (var column in new[] { "nameAr", "nameEn" })
            {
                if (Text(row, column) is null) Error(column, CoreErrorCodes.UnitNameRequired);
            }

            var rawDimension = Text(row, "dimension");
            var dimension = rawDimension is null ? null : UnitDimensions.Normalize(rawDimension);
            if (dimension is null || !UnitDimensions.IsValid(dimension))
                Error("dimension", CoreErrorCodes.UnitDimensionInvalid);

            var factor = Number(row, "toBaseFactor");
            if (factor <= 0) Error("toBaseFactor", CoreErrorCodes.UnitFactorInvalid);

            var baseCode = Text(row, "baseUnitCode")?.ToLowerInvariant();
            if (baseCode is not null)
            {
                if (baseCode == code || !known.TryGetValue(baseCode, out var baseUnit)
                    || baseUnit.Dimension != dimension || baseUnit.BaseUnitCode is not null)
                    Error("baseUnitCode", CoreErrorCodes.UnitBaseUnitInvalid);
                if (factor is null) Error("toBaseFactor", CoreErrorCodes.UnitFactorInvalid);
            }

            if (Number(row, "quantityDecimals") < 0)
                Error("quantityDecimals", CoreErrorCodes.UnitQuantityDecimalsInvalid);

            if (issues.Count == before && !HasUnreadableCell(row))
                known[code!] = (dimension!, baseCode);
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
            var unit = Unit.Create(
                Guid.CreateVersion7(), import.TenantId, Text(row, "code")!, Text(row, "nameAr")!, Text(row, "nameEn")!,
                Text(row, "dimension")!, (int)(Number(row, "sortOrder") ?? 0),
                (int)(Number(row, "quantityDecimals") ?? 2), Text(row, "baseUnitCode"), Number(row, "toBaseFactor"),
                Text(row, "symbolAr"), Text(row, "symbolEn"));
            unit.MarkImported();
            context.Units.Add(unit);
            ids.Add(unit.Id);
        }

        return Task.FromResult<IReadOnlyList<Guid>>(ids);
    }
}
