using Construction.Platform.Contracts;
using System.Data.Common;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary>
/// <c>core.cost_codes</c> import type. A parent may be defined by an earlier row of the same file, because
/// rows are written in file order.
/// </summary>
internal sealed class CostCodesImportHandler(CoreDbContext db, ITenantContext tenant, IClock clock)
    : CoreImportHandler(db, tenant, clock)
{
    private static readonly ImportColumn[] ColumnSet =
    [
        new("code", "الكود", "Code", ImportColumnType.Text, Required: true, Example: "010"),
        new("nameAr", "الاسم بالعربية", "Arabic name", ImportColumnType.Text, Required: true),
        new("nameEn", "الاسم بالإنجليزية", "English name", ImportColumnType.Text, Required: true),
        new("parentCode", "كود الأب", "Parent code", ImportColumnType.Text, Example: "07.M"),
        new("category", "الفئة", "Category", ImportColumnType.Text, Example: "material"),
        new("tradeCode", "كود التخصص", "Trade code", ImportColumnType.Text),
        new("defaultUnitCode", "الوحدة الافتراضية", "Default unit", ImportColumnType.Text),
        new("isPostable", "يقبل التسجيل", "Postable", ImportColumnType.Boolean),
        new("sortOrder", "الترتيب", "Sort order", ImportColumnType.WholeNumber)
    ];

    private sealed record Node(Guid Id, int Level, bool IsPostable, bool IsActive, string? Category);

    public override string Code => "core.cost_codes";

    public override string PermissionCode => CorePermissions.CostCodeImport;

    public override string NameAr => "أكواد التكلفة";

    public override string NameEn => "Cost codes";

    public override IReadOnlyList<ImportColumn> Columns => ColumnSet;

    // Same rule as a manual create: with a parent, the cell may hold the last segment or the whole code.
    private static string FullCode(string? parentCode, string code)
    {
        if (parentCode is null) return code;
        var prefix = parentCode + CostCodeHierarchy.PathSeparator;
        return code.StartsWith(prefix, StringComparison.Ordinal) ? code : prefix + code;
    }

    protected override async Task ValidateRowsAsync(
        CoreDbContext context,
        IReadOnlyList<ImportRowInput> rows,
        List<ImportValidationIssue> issues,
        CancellationToken ct)
    {
        var known = await context.CostCodes.AsNoTracking()
            .ToDictionaryAsync(c => c.Code, c => new Node(c.Id, c.Level, c.IsPostable, c.IsActive, c.Category),
                StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var taken = known.Keys.ToHashSet(StringComparer.Ordinal);
        var trades = await context.Trades.AsNoTracking()
            .ToDictionaryAsync(t => t.Code, t => t.IsEnabled, StringComparer.OrdinalIgnoreCase, ct)
            .ConfigureAwait(false);
        var units = (await context.Units.AsNoTracking().Where(u => u.IsActive).Select(u => u.Code)
            .ToListAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var before = issues.Count;
            void Error(string column, string code) =>
                issues.Add(new ImportValidationIssue(row.RowNo, column, code));

            var parentCode = Text(row, "parentCode");
            Node? parent = null;
            if (parentCode is not null && !known.TryGetValue(parentCode, out parent))
                Error("parentCode", CoreErrorCodes.CostCodeNotFound);

            var level = CostCodeHierarchy.MinLevel;
            if (parent is not null)
            {
                level = parent.Level + 1;
                if (level > CostCodeHierarchy.MaxLevel) Error("parentCode", CoreErrorCodes.CostCodeLevelInvalid);
                if (parent.IsPostable) Error("parentCode", CoreErrorCodes.CostCodeIsPostable);
                if (!parent.IsActive) Error("parentCode", CoreErrorCodes.CostCodeInactive);
            }

            var segment = Text(row, "code");
            var code = segment is null ? null : FullCode(parentCode, segment);
            if (code is null) Error("code", CoreErrorCodes.CostCodeCodeRequired);
            else if (!taken.Add(code)) Error("code", CoreErrorCodes.CostCodeCodeDuplicate);

            foreach (var column in new[] { "nameAr", "nameEn" })
            {
                if (Text(row, column) is null) Error(column, CoreErrorCodes.CostCodeNameRequired);
            }

            var category = Text(row, "category");
            var postable = Flag(row, "isPostable");
            if (category is not null && !CostCodeCategories.IsValid(CostCodeCategories.Normalize(category)))
                Error("category", CoreErrorCodes.CostCodeCategoryInvalid);
            else if (category is null && postable)
                Error("category", CoreErrorCodes.CostCodeCategoryRequired);
            else if (postable && parent?.Category is not null &&
                     !string.Equals(parent.Category, CostCodeCategories.Normalize(category!), StringComparison.OrdinalIgnoreCase))
                Error("category", CoreErrorCodes.CostCodeCategoryInvalid);

            if (Text(row, "tradeCode") is { } trade)
            {
                if (!trades.TryGetValue(trade, out var enabled)) Error("tradeCode", CoreErrorCodes.TradeNotFound);
                else if (!enabled) Error("tradeCode", CoreErrorCodes.TradeDisabled);
            }

            if (Text(row, "defaultUnitCode") is { } unit && !units.Contains(unit.ToLowerInvariant()))
                Error("defaultUnitCode", CoreErrorCodes.UnitNotFound);

            // A rejected row is not a usable parent, so its children are reported too.
            if (issues.Count == before && !HasUnreadableCell(row))
                known[code!] = new Node(Guid.Empty, level, postable, true,
                    category is null ? parent?.Category : CostCodeCategories.Normalize(category));
        }
    }

    protected override async Task<IReadOnlyList<Guid>> WriteRowsAsync(
        CoreDbContext context,
        EfOutboxWriter outbox,
        IReadOnlyList<ImportRowInput> rows,
        ImportContext import,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken ct)
    {
        var known = await context.CostCodes.AsNoTracking()
            .ToDictionaryAsync(c => c.Code, c => new Node(c.Id, c.Level, c.IsPostable, c.IsActive, c.Category),
                StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var trades = await context.Trades.AsNoTracking()
            .ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct)
            .ConfigureAwait(false);

        var ids = new List<Guid>(rows.Count);
        foreach (var row in rows)
        {
            var parentCode = Text(row, "parentCode");
            Node? parent = null;
            if (parentCode is not null && !known.TryGetValue(parentCode, out parent))
                throw new InvalidOperationException(CoreErrorCodes.CostCodeNotFound);
            // The data may have changed since the dry run.
            if (parent is { IsPostable: true })
                throw new InvalidOperationException(CoreErrorCodes.CostCodeIsPostable);

            Guid? tradeId = null;
            if (Text(row, "tradeCode") is { } trade)
            {
                tradeId = trades.TryGetValue(trade, out var found)
                    ? found
                    : throw new InvalidOperationException(CoreErrorCodes.TradeNotFound);
            }

            var code = FullCode(parentCode, Text(row, "code")!);
            var level = parent is null ? CostCodeHierarchy.MinLevel : parent.Level + 1;
            var costCode = CostCode.Create(
                Guid.CreateVersion7(), import.TenantId, code, Text(row, "nameAr")!, Text(row, "nameEn")!,
                level, code, (int)(Number(row, "sortOrder") ?? 0), Flag(row, "isPostable"),
                parent?.Id, Text(row, "category"), tradeId, Text(row, "defaultUnitCode"));
            costCode.MarkImported();
            context.CostCodes.Add(costCode);
            known[code] = new Node(costCode.Id, level, costCode.IsPostable, true, costCode.Category);
            outbox.Publish(new CostCodeCreatedV1(
                costCode.Id, costCode.Code, costCode.NameAr, costCode.Category,
                costCode.TradeId, costCode.ParentId, costCode.IsPostable, costCode.Path),
                actorId: import.ActorId);
            ids.Add(costCode.Id);
        }

        return ids;
    }
}
