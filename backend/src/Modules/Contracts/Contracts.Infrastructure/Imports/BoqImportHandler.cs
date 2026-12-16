using System.Data.Common;
using System.Globalization;
using Construction.Contracts.Contracts;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Imports;

/// <summary>
/// PLT-210 import type handler for hierarchical BOQ items (<c>contracts.boq</c>, Spec 09 §5.1).
/// </summary>
public sealed class BoqImportHandler(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IWorkPackageDirectory workPackageDirectory,
    IUnitConverter unitConverter) : IImportTypeHandler
{
    public const string TypeCode = "contracts.boq";
    public const string ContractIdOption = "contractId";

    private static readonly ImportColumn[] ColumnSet =
    [
        new("itemNo", "رقم البند", "Item no", ImportColumnType.Text, Required: true,
            Aliases: ["item_no", "itemNumber", "البند"], Example: "1.1"),
        new("kind", "النوع", "Kind", ImportColumnType.Text, Required: false,
            Aliases: ["type", "نوع البند"], Example: "item"),
        new("parentItemNo", "البند الأب", "Parent item no", ImportColumnType.Text, Required: false,
            Aliases: ["parent_item_no", "parentNo", "المجموعة"], Example: "1"),
        new("descriptionAr", "الوصف بالعربية", "Description (AR)", ImportColumnType.Text, Required: false,
            Aliases: ["description_ar", "الوصف"], Example: "أعمال الحفر"),
        new("descriptionEn", "الوصف بالإنجليزية", "Description (EN)", ImportColumnType.Text, Required: false,
            Aliases: ["description_en", "description", "Description"], Example: "Excavation works"),
        new("unitCode", "وحدة القياس", "Unit", ImportColumnType.Text, Required: false,
            Aliases: ["unit", "unit_code", "الوحدة"], Example: "m3"),
        new("qty", "الكمية", "Quantity", ImportColumnType.Number, Required: false,
            Aliases: ["originalQty", "original_qty", "quantity"], Example: "120.5"),
        new("rate", "سعر الوحدة", "Unit rate", ImportColumnType.Number, Required: false,
            Aliases: ["unitRate", "originalRate", "original_rate", "السعر"], Example: "45.00"),
        new("workPackageId", "حزمة العمل", "Work package", ImportColumnType.Identifier, Required: false,
            Aliases: ["work_package_id", "workPackage"], Example: "0f8fad5b-d9cb-469f-a165-70867728950e"),
        new("sortOrder", "الترتيب", "Sort order", ImportColumnType.WholeNumber, Required: false,
            Aliases: ["sort_order", "order"], Example: "10")
    ];

    public string Code => TypeCode;
    public string OwnerModule => ModuleInfo.Code;
    public string PermissionCode => ContractsPermissions.BoqImport;
    public string NameAr => "بنود المقايسة";
    public string NameEn => "BOQ items";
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
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<ImportValidationIssue>();
        if (!TryGetContractId(context, out var contractId))
        {
            issues.Add(new ImportValidationIssue(rows.Count > 0 ? rows[0].RowNo : 1, null, ContractsErrorCodes.ContractNotFound));
            return new ImportValidationResult(issues);
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, cancellationToken)
            .ConfigureAwait(false);

        if (contract is null)
        {
            issues.Add(new ImportValidationIssue(rows.Count > 0 ? rows[0].RowNo : 1, null, ContractsErrorCodes.ContractNotFound));
            return new ImportValidationResult(issues);
        }

        if (contract.Status != ContractStatus.Draft)
        {
            foreach (var r in rows)
            {
                issues.Add(new ImportValidationIssue(r.RowNo, null, ContractsErrorCodes.BoqLocked));
            }
            return new ImportValidationResult(issues);
        }

        var existingItems = await db.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId)
            .Select(b => new { b.ItemNo, b.Kind })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var existingItemNos = new HashSet<string>(existingItems.Select(x => x.ItemNo), StringComparer.OrdinalIgnoreCase);
        var existingGroupNos = new HashSet<string>(
            existingItems.Where(x => x.Kind == BoqItemKind.Group).Select(x => x.ItemNo),
            StringComparer.OrdinalIgnoreCase);

        var batchKinds = new Dictionary<string, BoqItemKind>(StringComparer.OrdinalIgnoreCase);
        var seenInBatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var itemNo = GetString(row, "itemNo")?.Trim();
            var kindRaw = GetString(row, "kind");
            var kindValid = TryResolveKind(kindRaw, out var kind);
            if (!kindValid)
            {
                issues.Add(new ImportValidationIssue(row.RowNo, "kind", ContractsErrorCodes.BoqItemInvalid));
            }

            if (string.IsNullOrWhiteSpace(itemNo))
            {
                issues.Add(new ImportValidationIssue(row.RowNo, "itemNo", ContractsErrorCodes.BoqItemInvalid));
                continue;
            }

            if (!seenInBatch.Add(itemNo) || existingItemNos.Contains(itemNo))
            {
                issues.Add(new ImportValidationIssue(row.RowNo, "itemNo", ContractsErrorCodes.DuplicateItemNo));
            }

            if (kindValid)
            {
                batchKinds[itemNo] = kind;
            }
        }

        var unitCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var wpCache = new Dictionary<Guid, bool>();

        foreach (var row in rows)
        {
            var descAr = GetString(row, "descriptionAr");
            var descEn = GetString(row, "descriptionEn");
            if (string.IsNullOrWhiteSpace(descAr) && string.IsNullOrWhiteSpace(descEn))
            {
                issues.Add(new ImportValidationIssue(row.RowNo, "descriptionEn", ContractsErrorCodes.BoqItemInvalid));
            }

            var parentNo = GetString(row, "parentItemNo")?.Trim();
            if (!string.IsNullOrWhiteSpace(parentNo))
            {
                var parentIsGroupInDb = existingGroupNos.Contains(parentNo);
                var parentIsGroupInBatch = batchKinds.TryGetValue(parentNo, out var parentKind) && parentKind == BoqItemKind.Group;
                if (!parentIsGroupInDb && !parentIsGroupInBatch)
                {
                    issues.Add(new ImportValidationIssue(row.RowNo, "parentItemNo", ContractsErrorCodes.BoqInvalidHierarchy));
                }
            }

            var kindRaw = GetString(row, "kind");
            if (!TryResolveKind(kindRaw, out var kind))
            {
                // Invalid kind was already reported in the first pass; do not silently coerce to Item.
                continue;
            }

            if (kind.IsPricedLeaf())
            {
                var unitCode = GetString(row, "unitCode")?.Trim();
                if (string.IsNullOrWhiteSpace(unitCode))
                {
                    issues.Add(new ImportValidationIssue(row.RowNo, "unitCode", ContractsErrorCodes.BoqItemInvalid));
                }
                else
                {
                    if (!unitCache.TryGetValue(unitCode, out var unitExists))
                    {
                        unitExists = await unitConverter.UnitExistsAsync(unitCode, cancellationToken).ConfigureAwait(false);
                        unitCache[unitCode] = unitExists;
                    }
                    if (!unitExists)
                    {
                        issues.Add(new ImportValidationIssue(row.RowNo, "unitCode", ContractsErrorCodes.BoqItemInvalid));
                    }
                }

                if (!TryGetDecimal(row, "qty", out var qty) || qty < 0m)
                {
                    issues.Add(new ImportValidationIssue(row.RowNo, "qty", ContractsErrorCodes.BoqItemInvalid));
                }

                if (!TryGetDecimal(row, "rate", out var rate) || rate < 0m)
                {
                    issues.Add(new ImportValidationIssue(row.RowNo, "rate", ContractsErrorCodes.BoqItemInvalid));
                }

                var wpRaw = GetString(row, "workPackageId")?.Trim();
                if (string.IsNullOrWhiteSpace(wpRaw))
                {
                    // BR-CON-03: preview warns on unmapped items without blocking commit.
                    issues.Add(new ImportValidationIssue(
                        row.RowNo,
                        "workPackageId",
                        ContractsErrorCodes.BoqUnmappedWorkPackage,
                        ImportSeverity.Warning));
                }
                else if (Guid.TryParse(wpRaw, out var wpId))
                {
                    if (!wpCache.TryGetValue(wpId, out var wpExists))
                    {
                        wpExists = await workPackageDirectory
                            .ExistsInProjectAsync(contract.ProjectId, wpId, cancellationToken)
                            .ConfigureAwait(false);
                        wpCache[wpId] = wpExists;
                    }

                    if (!wpExists)
                    {
                        issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", ContractsErrorCodes.WpOtherProject));
                    }
                }
                else
                {
                    issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", ContractsErrorCodes.WpOtherProject));
                }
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
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!TryGetContractId(context, out var contractId) || !tenantContext.HasTenant)
        {
            return Array.Empty<Guid>();
        }

        var options = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var localDb = new ContractsDbContext(options, tenantContext);
        await localDb.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

        var existingByItemNo = await localDb.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId)
            .ToDictionaryAsync(b => b.ItemNo, b => b.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var tenantId = tenantContext.Current;
        var pending = new List<(ImportRowInput Row, string ItemNo, BoqItemKind Kind, string? ParentNo)>();

        foreach (var row in rows)
        {
            var itemNo = GetString(row, "itemNo")?.Trim();
            if (string.IsNullOrWhiteSpace(itemNo))
            {
                continue;
            }

            if (!TryResolveKind(GetString(row, "kind"), out var kind))
            {
                // Never silently coerce an invalid kind into Item during commit.
                continue;
            }

            var parentNo = GetString(row, "parentItemNo")?.Trim();
            pending.Add((row, itemNo, kind, string.IsNullOrWhiteSpace(parentNo) ? null : parentNo));
        }

        // Insert groups before items so ParentId resolves deterministically inside the batch.
        var ordered = pending
            .OrderBy(p => p.Kind == BoqItemKind.Group ? 0 : 1)
            .ThenBy(p => p.Row.RowNo)
            .ToList();

        var createdIds = new List<Guid>();
        foreach (var entry in ordered)
        {
            Guid? parentId = null;
            if (entry.ParentNo is not null && existingByItemNo.TryGetValue(entry.ParentNo, out var resolvedParentId))
            {
                parentId = resolvedParentId;
            }

            var wpRaw = GetString(entry.Row, "workPackageId")?.Trim();
            Guid? workPackageId = Guid.TryParse(wpRaw, out var parsedWp) ? parsedWp : null;

            _ = TryGetDecimal(entry.Row, "qty", out var qty);
            _ = TryGetDecimal(entry.Row, "rate", out var rate);
            TryGetInt(entry.Row, "sortOrder", out var sortOrder);
            if (sortOrder == 0)
            {
                sortOrder = entry.Row.RowNo * 10;
            }

            var created = BoqItem.Create(
                tenantId,
                contractId,
                parentId,
                entry.ItemNo,
                entry.Kind,
                GetString(entry.Row, "descriptionAr"),
                GetString(entry.Row, "descriptionEn"),
                GetString(entry.Row, "unitCode"),
                qty,
                rate,
                workPackageId,
                costCodeId: null,
                sortOrder,
                importBatchId: null,
                context.ActorId,
                now);

            if (created.IsFailure)
            {
                continue;
            }

            localDb.BoqItems.Add(created.Value);
            existingByItemNo[entry.ItemNo] = created.Value.Id;
            createdIds.Add(created.Value.Id);
        }

        if (createdIds.Count > 0)
        {
            await localDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return createdIds;
    }

    private static bool TryResolveKind(string? raw, out BoqItemKind kind)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            kind = BoqItemKind.Item;
            return true;
        }

        return ContractEnumExtensions.TryParseBoqItemKind(raw, out kind);
    }

    private static bool TryGetContractId(ImportContext context, out Guid contractId)
    {
        contractId = Guid.Empty;
        return context.Options is not null
            && context.Options.TryGetValue(ContractIdOption, out var raw)
            && !string.IsNullOrWhiteSpace(raw)
            && Guid.TryParse(raw, out contractId);
    }

    private static string? GetString(ImportRowInput row, string key)
    {
        if (row.Parsed.TryGetValue(key, out var parsed) && parsed is not null)
        {
            return parsed.ToString();
        }

        return row.Raw.TryGetValue(key, out var raw) ? raw : null;
    }

    private static bool TryGetDecimal(ImportRowInput row, string key, out decimal parsed)
    {
        parsed = 0m;
        if (row.Parsed.TryGetValue(key, out var rawObj) && rawObj is not null)
        {
            return rawObj switch
            {
                decimal d => (parsed = d) >= decimal.MinValue,
                int i => (parsed = i) >= decimal.MinValue,
                long l => (parsed = l) >= decimal.MinValue,
                double dbl => (parsed = (decimal)dbl) >= decimal.MinValue,
                _ => decimal.TryParse(rawObj.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed)
            };
        }

        if (row.Raw.TryGetValue(key, out var rawStr) && !string.IsNullOrWhiteSpace(rawStr))
        {
            return decimal.TryParse(rawStr, NumberStyles.Number, CultureInfo.InvariantCulture, out parsed);
        }

        return true;
    }

    private static void TryGetInt(ImportRowInput row, string key, out int parsed)
    {
        parsed = 0;
        if (row.Parsed.TryGetValue(key, out var rawObj) && rawObj is not null)
        {
            if (rawObj is int i)
            {
                parsed = i;
                return;
            }

            if (rawObj is long l)
            {
                parsed = (int)l;
                return;
            }

            _ = int.TryParse(rawObj.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);
            return;
        }

        if (row.Raw.TryGetValue(key, out var rawStr) && !string.IsNullOrWhiteSpace(rawStr))
        {
            _ = int.TryParse(rawStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);
        }
    }
}
