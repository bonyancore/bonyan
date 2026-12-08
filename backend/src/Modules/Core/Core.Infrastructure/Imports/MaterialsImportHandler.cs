using System.Data.Common;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary>
/// <c>core.materials</c> import type (spec 02 §7.5). Platform owns upload, dry run and commit;
/// this handler applies the same rules as a manual create and writes only core tables.
/// </summary>
internal sealed class MaterialsImportHandler(
    CoreDbContext db,
    ITenantContext tenant,
    ICorePlatformGateway platform,
    IClock clock,
    bool requiresReview) : IImportTypeHandler
{
    private static readonly ImportColumn[] ColumnSet =
    [
        new("categoryCode", "كود التصنيف", "Category code", ImportColumnType.Text, Required: true, Example: "CEM"),
        new("nameAr", "الاسم بالعربية", "Arabic name", ImportColumnType.Text, Required: true),
        new("nameEn", "الاسم بالإنجليزية", "English name", ImportColumnType.Text, Required: true),
        new("baseUnitCode", "وحدة القياس", "Base unit", ImportColumnType.Text, Required: true, Example: "kg"),
        new("purchaseUnitCode", "وحدة الشراء", "Purchase unit", ImportColumnType.Text),
        new("specTextAr", "المواصفة بالعربية", "Arabic specification", ImportColumnType.Text),
        new("specTextEn", "المواصفة بالإنجليزية", "English specification", ImportColumnType.Text),
        new("standardRef", "المرجع القياسي", "Standard reference", ImportColumnType.Text),
        new("specs", "الخصائص", "Specs (JSON)", ImportColumnType.Text, Example: "{\"grade\":\"42.5N\"}"),
        new("validityDays", "أيام صلاحية السعر", "Validity days", ImportColumnType.WholeNumber)
    ];

    public string Code => "core.materials";

    public string OwnerModule => "core";

    public string PermissionCode => CorePermissions.MaterialImport;

    public string NameAr => "المواد";

    public string NameEn => "Materials";

    public IReadOnlyList<ImportColumn> Columns => ColumnSet;

    public bool SupportsSkipErrors => true;

    public int MaxRows => 5_000;

    public bool RequiresSecondVerification => false;

    public async Task<ImportValidationResult> ValidateAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var categories = await db.MaterialCategories.AsNoTracking()
            .Where(c => c.IsActive)
            .ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);
        var unitCodes = (await db.Units.AsNoTracking().Where(u => u.IsActive).Select(u => u.Code)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var attributes = (await db.MaterialCategoryAttributes.AsNoTracking()
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(a => a.CategoryId);
        var existing = (await db.Materials.AsNoTracking().Select(m => m.SearchText)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

        var issues = new List<ImportValidationIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            void Error(string column, string code) =>
                issues.Add(new ImportValidationIssue(row.RowNo, column, code));

            MaterialCategory? category = null;
            if (!categories.TryGetValue((Text(row, "categoryCode") ?? "").ToUpperInvariant(), out category))
                Error("categoryCode", CoreErrorCodes.MaterialCategoryNotFound);

            foreach (var column in new[] { "nameAr", "nameEn" })
            {
                if (Text(row, column) is null) Error(column, CoreErrorCodes.MaterialNameRequired);
            }

            foreach (var column in new[] { "baseUnitCode", "purchaseUnitCode" })
            {
                var unit = Text(row, column)?.ToLowerInvariant();
                if ((unit is null && column == "baseUnitCode") || (unit is not null && !unitCodes.Contains(unit)))
                    Error(column, CoreErrorCodes.UnitNotFound);
            }

            if (Number(row, "validityDays") is < 1)
                Error("validityDays", CoreErrorCodes.MaterialValidityInvalid);

            if (!TryReadSpecs(row, out var specs)
                || (category is not null && MaterialService.ValidateSpecs(specs, [.. attributes[category.Id]]) is not null))
                Error("specs", CoreErrorCodes.MaterialSpecsInvalid);

            var searchText = SearchText(row);
            if (searchText.Length > 0 && (existing.Contains(searchText) || !seen.Add(searchText)))
            {
                issues.Add(new ImportValidationIssue(
                    row.RowNo, "nameAr", CoreErrorCodes.MaterialDuplicateWarning, ImportSeverity.Warning));
            }
        }

        return new ImportValidationResult(issues);
    }

    public async Task<IReadOnlyList<Guid>> CommitChunkAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);

        await using var coreDb = new CoreDbContext(
            new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(connection)
                .UseSnakeCaseNamingConvention()
                .Options,
            tenant);
        await coreDb.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
        var outbox = new EfOutboxWriter(coreDb, tenant, clock);

        var categories = await coreDb.MaterialCategories.AsNoTracking()
            .Where(c => c.IsActive)
            .ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);

        var ids = new List<Guid>(rows.Count);
        var now = clock.UtcNow.UtcDateTime;
        foreach (var row in rows)
        {
            if (!categories.TryGetValue((Text(row, "categoryCode") ?? "").ToUpperInvariant(), out var category))
                throw new InvalidOperationException(CoreErrorCodes.MaterialCategoryNotFound);
            if (!TryReadSpecs(row, out var specs))
                throw new InvalidOperationException(CoreErrorCodes.MaterialSpecsInvalid);

            var id = Guid.CreateVersion7();
            var code = await platform.AllocateMaterialNumberAsync(connection, transaction, id, cancellationToken)
                .ConfigureAwait(false);
            var material = Material.Create(
                id, context.TenantId, code, category.Id, Text(row, "nameAr")!, Text(row, "nameEn")!,
                Text(row, "baseUnitCode")!, SearchText(row), requiresReview,
                Text(row, "specTextAr"), Text(row, "specTextEn"), Text(row, "standardRef"), specs,
                Text(row, "purchaseUnitCode"), validityDaysOverride: (int?)Number(row, "validityDays"));
            material.MarkImported();
            material.CreatedAt = now;
            material.CreatedBy = context.ActorId;
            material.UpdatedAt = now;
            material.UpdatedBy = context.ActorId;

            coreDb.Materials.Add(material);
            outbox.Publish(new MaterialCreatedV1(
                material.Id, material.Code, material.NameAr, material.CategoryId, material.BaseUnitCode,
                material.Status.ToDbValue(), material.ValidityDaysOverride ?? category.ValidityDays),
                actorId: context.ActorId);
            ids.Add(id);
        }

        await coreDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ids;
    }

    private static string? Text(ImportRowInput row, string key) =>
        row.Raw.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    // At dry run the parsed value is a number; at commit it has been read back from jsonb.
    private static decimal? Number(ImportRowInput row, string key)
    {
        if (!row.Parsed.TryGetValue(key, out var value) || value is null) return null;
        if (value is JsonElement element)
            return element.ValueKind == JsonValueKind.Number ? element.GetDecimal() : null;
        return Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string SearchText(ImportRowInput row) => MaterialNormalization.BuildSearchText(
        Text(row, "nameAr") ?? "", Text(row, "nameEn") ?? "", Text(row, "specTextAr"), Text(row, "specTextEn"));

    private static bool TryReadSpecs(ImportRowInput row, out JsonDocument? specs)
    {
        specs = null;
        var raw = Text(row, "specs");
        if (raw is null) return true;
        try
        {
            specs = JsonDocument.Parse(raw);
            return specs.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
