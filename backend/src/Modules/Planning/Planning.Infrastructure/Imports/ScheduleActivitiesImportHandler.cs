using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Imports;

/// <summary>PLT-210 import type handler for schedule activities (Excel/CSV through the Platform pipeline).</summary>
public sealed class ScheduleActivitiesImportHandler(
    PlanningDbContext db,
    ITenantContext tenant,
    IClock clock,
    IPlanningCoreReferenceValidator references) : IImportTypeHandler
{
    public const string TypeCode = "planning.schedule_activities";
    public const string ScheduleIdOption = "scheduleId";

    private static readonly ImportColumn[] ColumnSet =
    [
        new("wbsCode", "كود تقسيم العمل", "WBS code", ImportColumnType.Text, Required: true,
            Aliases: ["wbs_code", "wbs", "WBS"], Example: "1.1"),
        new("activityCode", "كود النشاط", "Activity code", ImportColumnType.Text, Required: true,
            Aliases: ["activity_code", "code"], Example: "A-0001"),
        new("nameEn", "الاسم بالإنجليزية", "Name (EN)", ImportColumnType.Text, Required: false,
            Aliases: ["name", "name_en"], Example: "Excavation"),
        new("nameAr", "الاسم بالعربية", "Name (AR)", ImportColumnType.Text, Required: false,
            Aliases: ["name_ar"], Example: "أعمال الحفر"),
        new("type", "النوع", "Type", ImportColumnType.Text, Required: true,
            Aliases: ["activity_type"], Example: "task"),
        new("durationDays", "المدة بالأيام", "Duration (days)", ImportColumnType.WholeNumber, Required: false,
            Aliases: ["duration_days", "duration"], Example: "5"),
        new("workPackageId", "حزمة العمل", "Work package", ImportColumnType.Identifier, Required: false,
            Aliases: ["work_package_id"], Example: "0f8fad5b-d9cb-469f-a165-70867728950e"),
        new("zoneId", "المنطقة", "Zone", ImportColumnType.Identifier, Required: false,
            Aliases: ["zone_id"], Example: "0f8fad5b-d9cb-469f-a165-70867728950e"),
        new("parentWbs", "كود الأب", "Parent WBS", ImportColumnType.Text, Required: false,
            Aliases: ["parent_wbs", "parent"], Example: "1"),
        new("plannedQuantity", "الكمية المخططة", "Planned quantity", ImportColumnType.Number, Required: false,
            Aliases: ["planned_quantity", "quantity"], Example: "100"),
        new("unitCode", "الوحدة", "Unit", ImportColumnType.Text, Required: false,
            Aliases: ["unit_code", "unit"], Example: "m3"),
        new("plannedStart", "بداية مخططة", "Planned start", ImportColumnType.Date, Required: false,
            Aliases: ["planned_start", "start"], Example: "2026-12-05"),
        new("plannedFinish", "نهاية مخططة", "Planned finish", ImportColumnType.Date, Required: false,
            Aliases: ["planned_finish", "finish"], Example: "2026-12-10")
    ];

    public string Code => TypeCode;
    public string OwnerModule => "planning";
    public string PermissionCode => PlanningPermissions.ScheduleManage;
    public string NameAr => "أنشطة الجدول الزمني";
    public string NameEn => "Schedule activities";
    public IReadOnlyList<ImportColumn> Columns => ColumnSet;
    public bool SupportsSkipErrors => false;
    public int MaxRows => 1_000;
    public bool RequiresSecondVerification => false;

    public async Task<ImportValidationResult> ValidateAsync(
        IReadOnlyList<ImportRowInput> rows, ImportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<ImportValidationIssue>();
        var firstRow = rows.Count > 0 ? rows[0].RowNo : 1;
        if (!TryGetScheduleId(context, out var scheduleId))
        {
            issues.Add(new ImportValidationIssue(firstRow, null, PlanningErrorCodes.ScheduleNotFound));
            return new ImportValidationResult(issues);
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var schedule = await db.Schedules.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
        {
            issues.Add(new ImportValidationIssue(firstRow, null, PlanningErrorCodes.ScheduleNotFound));
            return new ImportValidationResult(issues);
        }
        if (schedule.Status != ScheduleStatus.Active)
        {
            foreach (var row in rows)
                issues.Add(new ImportValidationIssue(row.RowNo, null, PlanningErrorCodes.ScheduleFrozen));
            return new ImportValidationResult(issues);
        }

        var existing = await db.Activities.AsNoTracking()
            .Where(x => x.ScheduleId == scheduleId && !x.IsDeleted)
            .Select(x => new { x.WbsCode, x.ActivityCode, x.Type })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var existingWbs = existing.ToDictionary(x => x.WbsCode, StringComparer.OrdinalIgnoreCase);
        var existingCodes = existing.Select(x => x.ActivityCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var batchRows = new Dictionary<string, (string Type, int RowNo)>(StringComparer.OrdinalIgnoreCase);
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var referenceCache = new Dictionary<(Guid?, Guid?), bool>();

        foreach (var row in rows)
        {
            var wbs = GetString(row, "wbsCode")?.Trim();
            var code = GetString(row, "activityCode")?.Trim();
            var nameEn = GetString(row, "nameEn")?.Trim();
            var nameAr = GetString(row, "nameAr")?.Trim();
            var typeRaw = GetString(row, "type")?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(wbs))
                issues.Add(new ImportValidationIssue(row.RowNo, "wbsCode", PlanningErrorCodes.ActivityWbsRequired));
            if (string.IsNullOrWhiteSpace(code))
                issues.Add(new ImportValidationIssue(row.RowNo, "activityCode", PlanningErrorCodes.ActivityCodeRequired));
            if (string.IsNullOrWhiteSpace(nameEn) && string.IsNullOrWhiteSpace(nameAr))
                issues.Add(new ImportValidationIssue(row.RowNo, "nameEn", PlanningErrorCodes.ActivityNameRequired));
            var typeValid = typeRaw is "task" or "milestone" or "summary";
            if (!typeValid)
                issues.Add(new ImportValidationIssue(row.RowNo, "type", PlanningErrorCodes.ActivityTypeInvalid));
            if (!string.IsNullOrWhiteSpace(wbs) && !string.IsNullOrWhiteSpace(code))
            {
                if (existingWbs.ContainsKey(wbs) || existingCodes.Contains(code) || !batchRows.TryAdd(wbs, (typeRaw ?? "", row.RowNo)) ||
                    !seenCodes.Add(code))
                    issues.Add(new ImportValidationIssue(row.RowNo, "wbsCode", PlanningErrorCodes.ActivityDuplicate));
            }

            var durationParsed = TryGetInt(row, "durationDays", out var duration);
            if (!durationParsed || duration < 0)
                issues.Add(new ImportValidationIssue(row.RowNo, "durationDays", PlanningErrorCodes.ActivityDurationInvalid));
            else if (typeRaw == "task" && duration < 1)
                issues.Add(new ImportValidationIssue(row.RowNo, "durationDays", PlanningErrorCodes.ActivityDurationInvalid));
            else if (typeRaw is "milestone" or "summary" && duration != 0)
                issues.Add(new ImportValidationIssue(row.RowNo, "durationDays", PlanningErrorCodes.ActivityDurationInvalid));

            var parentRaw = GetString(row, "parentWbs")?.Trim();
            if (!string.IsNullOrWhiteSpace(parentRaw) && !existingWbs.ContainsKey(parentRaw) &&
                !batchRows.ContainsKey(parentRaw))
                issues.Add(new ImportValidationIssue(row.RowNo, "parentWbs", PlanningErrorCodes.ActivityParentInvalid));

            var wpValid = TryGetGuid(row, "workPackageId", out var wp);
            var zoneValid = TryGetGuid(row, "zoneId", out var zone);
            if (!wpValid || !zoneValid)
            {
                issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", PlanningErrorCodes.ActivityReferenceInvalid));
            }
            else
            {
                if (!referenceCache.TryGetValue((wp, zone), out var valid))
                {
                    valid = (await references.ValidateActivityReferencesAsync(schedule.ProjectId, wp, zone, cancellationToken)
                        .ConfigureAwait(false)).IsSuccess;
                    referenceCache[(wp, zone)] = valid;
                }
                if (!valid)
                    issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", PlanningErrorCodes.ActivityReferenceInvalid));
            }

            if (typeRaw is "task" or "milestone" && wp is null)
                issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", PlanningErrorCodes.WorkPackageRequired));
            if (typeRaw == "summary" && wp is not null)
                issues.Add(new ImportValidationIssue(row.RowNo, "workPackageId", PlanningErrorCodes.SummaryCannotHaveWorkPackage));

            var hasQty = TryGetDecimal(row, "plannedQuantity", out var qty);
            var unitCode = GetString(row, "unitCode")?.Trim();
            if (!hasQty || (string.IsNullOrWhiteSpace(unitCode) != (GetString(row, "plannedQuantity") is null)))
                issues.Add(new ImportValidationIssue(row.RowNo, "plannedQuantity", PlanningErrorCodes.ActivityQuantityUnitPairRequired));
            else if (qty < 0m)
                issues.Add(new ImportValidationIssue(row.RowNo, "plannedQuantity", PlanningErrorCodes.ActivityQuantityInvalid));

            var startValid = TryGetDate(row, "plannedStart", out var start);
            var finishValid = TryGetDate(row, "plannedFinish", out var finish);
            if (!startValid || !finishValid || (start is not null && finish is not null && finish < start))
                issues.Add(new ImportValidationIssue(row.RowNo, "plannedFinish", PlanningErrorCodes.ActivityDatesInvalid));
        }

        return new ImportValidationResult(issues);
    }

    public async Task<IReadOnlyList<Guid>> CommitChunkAsync(
        IReadOnlyList<ImportRowInput> rows, ImportContext context, DbConnection connection,
        DbTransaction transaction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (!TryGetScheduleId(context, out var scheduleId) || !tenant.HasTenant)
            return [];

        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var localDb = new PlanningDbContext(options, tenant);
        await localDb.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
        var schedule = await localDb.Schedules.Include(x => x.Activities)
            .SingleOrDefaultAsync(x => x.Id == scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null) return [];

        var idByWbs = schedule.Activities.Where(x => !x.IsDeleted)
            .ToDictionary(x => x.WbsCode, x => x.Id, StringComparer.OrdinalIgnoreCase);
        var parsed = new List<(ImportRowInput Row, ScheduleRow Value)>();
        foreach (var row in rows)
        {
            var wbs = GetString(row, "wbsCode")?.Trim();
            var code = GetString(row, "activityCode")?.Trim();
            var typeRaw = GetString(row, "type")?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(wbs) || string.IsNullOrWhiteSpace(code) || typeRaw is not ("task" or "milestone" or "summary"))
                continue;
            _ = TryGetInt(row, "durationDays", out var duration);
            _ = TryGetDecimal(row, "plannedQuantity", out var qty);
            _ = TryGetDate(row, "plannedStart", out var start);
            _ = TryGetDate(row, "plannedFinish", out var finish);
            _ = TryGetGuid(row, "workPackageId", out var workPackageId);
            _ = TryGetGuid(row, "zoneId", out var zoneId);
            parsed.Add((row, new ScheduleRow(wbs, code, GetString(row, "nameAr")?.Trim(),
                GetString(row, "nameEn")?.Trim(), typeRaw, duration, workPackageId, zoneId,
                GetString(row, "parentWbs")?.Trim(),
                GetString(row, "plannedQuantity") is null ? null : qty,
                GetString(row, "unitCode")?.Trim(), start, finish)));
        }

        var createdIds = new List<Guid>(parsed.Count);
        var pending = parsed;
        while (pending.Count > 0)
        {
            var ready = pending.Where(item => item.Value.ParentWbs is null ||
                idByWbs.ContainsKey(item.Value.ParentWbs)).ToList();
            if (ready.Count == 0) break;
            foreach (var (_, value) in ready)
            {
                var id = Guid.CreateVersion7();
                Guid? parentId = value.ParentWbs is not null && idByWbs.TryGetValue(value.ParentWbs, out var found)
                    ? found : null;
                var activity = Activity.Create(id, schedule.TenantId, schedule.Id, schedule.ProjectId,
                    value.WbsCode, value.ActivityCode, value.NameAr, value.NameEn,
                    ParseType(value.Type), value.DurationDays, value.WorkPackageId, value.ZoneId,
                    parentId, value.PlannedQuantity, value.UnitCode, value.PlannedStart, value.PlannedFinish);
                var now = clock.UtcNow.UtcDateTime;
                activity.CreatedAt = now;
                activity.CreatedBy = context.ActorId;
                activity.UpdatedAt = now;
                activity.UpdatedBy = context.ActorId;
                schedule.AddActivity(activity);
                idByWbs[value.WbsCode] = id;
                createdIds.Add(id);
            }
            pending = pending.Where(item => !idByWbs.ContainsKey(item.Value.WbsCode)).ToList();
        }
        if (createdIds.Count > 0)
            await localDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return createdIds;
    }

    private static ActivityType ParseType(string type) => type switch
    {
        "milestone" => ActivityType.Milestone,
        "summary" => ActivityType.Summary,
        _ => ActivityType.Task
    };

    private static bool TryGetScheduleId(ImportContext context, out Guid scheduleId)
    {
        scheduleId = Guid.Empty;
        return context.Options is not null &&
               context.Options.TryGetValue(ScheduleIdOption, out var raw) &&
               Guid.TryParse(raw, out scheduleId) && scheduleId != Guid.Empty;
    }

    private static string? GetString(ImportRowInput row, string key)
    {
        if (row.Parsed.TryGetValue(key, out var parsed) && parsed is not null)
            return parsed is JsonElement element ? element.ToString() : parsed.ToString();
        return row.Raw.TryGetValue(key, out var raw) ? raw : null;
    }

    private static bool TryGetDecimal(ImportRowInput row, string key, out decimal value)
    {
        value = 0m;
        if (row.Parsed.TryGetValue(key, out var rawObj) && rawObj is not null)
        {
            return rawObj switch
            {
                decimal d => (value = d) >= decimal.MinValue,
                int i => (value = i) >= decimal.MinValue,
                long l => (value = l) >= decimal.MinValue,
                double dbl => (value = (decimal)dbl) >= decimal.MinValue,
                JsonElement { ValueKind: JsonValueKind.Number } element => (value = element.GetDecimal()) >= decimal.MinValue,
                _ => decimal.TryParse(rawObj.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            };
        }
        if (row.Raw.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw))
            return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
        return true;
    }

    private static bool TryGetInt(ImportRowInput row, string key, out int value)
    {
        value = 0;
        if (row.Parsed.TryGetValue(key, out var rawObj) && rawObj is not null)
        {
            if (rawObj is int intValue) { value = intValue; return true; }
            if (rawObj is long longValue and >= int.MinValue and <= int.MaxValue) { value = (int)longValue; return true; }
            if (rawObj is JsonElement { ValueKind: JsonValueKind.Number } element) return element.TryGetInt32(out value);
            return int.TryParse(rawObj.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
        var raw = GetString(row, key);
        if (string.IsNullOrWhiteSpace(raw)) return true;
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryGetGuid(ImportRowInput row, string key, out Guid? value)
    {
        value = null;
        var raw = GetString(row, key);
        if (string.IsNullOrWhiteSpace(raw)) return true;
        if (!Guid.TryParse(raw, out var parsed) || parsed == Guid.Empty) return false;
        value = parsed;
        return true;
    }

    private static bool TryGetDate(ImportRowInput row, string key, out DateOnly? value)
    {
        value = null;
        if (row.Parsed.TryGetValue(key, out var rawObj) && rawObj is not null)
        {
            if (rawObj is DateOnly dateOnly) { value = dateOnly; return true; }
            if (rawObj is DateTime dateTime) { value = DateOnly.FromDateTime(dateTime); return true; }
            var textParsed = rawObj is JsonElement element ? element.ToString() : rawObj.ToString();
            if (string.IsNullOrWhiteSpace(textParsed)) return true;
            if (DateOnly.TryParse(textParsed, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            {
                value = parsedDate;
                return true;
            }
            return false;
        }
        var raw = GetString(row, key);
        if (string.IsNullOrWhiteSpace(raw)) return true;
        if (DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            value = date;
            return true;
        }
        return false;
    }

    private sealed record ScheduleRow(string WbsCode, string ActivityCode, string? NameAr, string? NameEn,
        string Type, int DurationDays, Guid? WorkPackageId, Guid? ZoneId, string? ParentWbs,
        decimal? PlannedQuantity, string? UnitCode, DateOnly? PlannedStart, DateOnly? PlannedFinish);
}
