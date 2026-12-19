using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using System.Text.Json;

namespace Construction.Planning.Core.Domain.DailyReports;

public sealed record DailyReportEquipment(string Name, int Quantity, decimal? Hours);
public sealed record DailyReportDelivery(Guid? MaterialId, string Description, decimal Quantity,
    string UnitCode, Guid? GoodsReceiptId = null);
public sealed record DailyReportVisitor(string Name, string? Organization, string? Purpose, int Count);
public sealed record DailyReportBlocker(string Description, string? Severity);
public sealed record DailyReportQuantityLine(Guid ActivityId, decimal QuantityDone, string? UnitCode);

public sealed class DailyReport : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private const int MaxStructuredItems = 200;

    private DailyReport() { }
    public Guid Id { get; private set; }
    public string ReportNo { get; private set; } = default!;
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public DateOnly ReportDate { get; private set; }
    public Guid AuthorId { get; private set; }
    public string? Weather { get; private set; }
    public int ManpowerTotal { get; private set; }
    public bool WorkStopped { get; private set; }
    public string? SummaryNote { get; private set; }
    public string? ReviewNote { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? LockedAt { get; private set; }
    public bool IsLate { get; private set; }
    public string Status { get; private set; } = default!;
    public string EquipmentJson { get; private set; } = "[]";
    public string DeliveriesJson { get; private set; } = "[]";
    public string VisitorsJson { get; private set; } = "[]";
    public string BlockersJson { get; private set; } = "[]";
    public string QuantityLinesJson { get; private set; } = "[]";
    public IReadOnlyList<DailyReportEquipment> Equipment => Read<DailyReportEquipment>(EquipmentJson);
    public IReadOnlyList<DailyReportDelivery> Deliveries => Read<DailyReportDelivery>(DeliveriesJson);
    public IReadOnlyList<DailyReportVisitor> Visitors => Read<DailyReportVisitor>(VisitorsJson);
    public IReadOnlyList<DailyReportBlocker> Blockers => Read<DailyReportBlocker>(BlockersJson);
    public IReadOnlyList<DailyReportQuantityLine> QuantityLines => Read<DailyReportQuantityLine>(QuantityLinesJson);
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static DailyReport Create(Guid id, TenantId tenantId, Guid projectId, DateOnly reportDate,
        Guid authorId, string reportNo)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || reportDate == default || authorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(reportNo))
            throw new DomainRuleViolation("planning.daily_report_invalid");
        return new DailyReport { Id = id, TenantId = tenantId, ProjectId = projectId,
            ReportDate = reportDate, AuthorId = authorId, ReportNo = reportNo.Trim(), Status = "draft" };
    }

    public void Edit(Guid actorId, string? weather, int manpowerTotal, bool workStopped, string? summaryNote,
        IReadOnlyCollection<DailyReportEquipment>? equipment = null,
        IReadOnlyCollection<DailyReportDelivery>? deliveries = null,
        IReadOnlyCollection<DailyReportVisitor>? visitors = null,
        IReadOnlyCollection<DailyReportBlocker>? blockers = null,
        IReadOnlyCollection<DailyReportQuantityLine>? quantityLines = null)
    {
        if (actorId != AuthorId || Status is not ("draft" or "returned"))
            throw new DomainRuleViolation("planning.daily_report_locked");
        if (manpowerTotal < 0 || (weather?.Trim().Length ?? 0) > 16 || (summaryNote?.Trim().Length ?? 0) > 4000)
            throw new DomainRuleViolation("planning.daily_report_invalid");
        var normalizedEquipment = ValidateEquipment(equipment ?? []);
        var normalizedDeliveries = ValidateDeliveries(deliveries ?? []);
        var normalizedVisitors = ValidateVisitors(visitors ?? []);
        var normalizedBlockers = ValidateBlockers(blockers ?? []);
        var normalizedLines = ValidateQuantityLines(quantityLines ?? []);
        Weather = string.IsNullOrWhiteSpace(weather) ? null : weather.Trim();
        ManpowerTotal = manpowerTotal;
        WorkStopped = workStopped;
        SummaryNote = string.IsNullOrWhiteSpace(summaryNote) ? null : summaryNote.Trim();
        EquipmentJson = JsonSerializer.Serialize(normalizedEquipment);
        DeliveriesJson = JsonSerializer.Serialize(normalizedDeliveries);
        VisitorsJson = JsonSerializer.Serialize(normalizedVisitors);
        BlockersJson = JsonSerializer.Serialize(normalizedBlockers);
        QuantityLinesJson = JsonSerializer.Serialize(normalizedLines);
    }

    public void Submit(Guid actorId, DateTimeOffset submittedAt, TimeZoneInfo projectTimeZone,
        TimeOnly cutoff)
    {
        if (Status == "locked")
            throw new DomainRuleViolation("planning.daily_report_locked");
        if (actorId != AuthorId || Status is not ("draft" or "returned"))
            throw new DomainRuleViolation("planning.daily_report_wrong_state");
        if (Weather is not ("clear" or "hot" or "windy" or "dusty" or "rain" or "other") ||
            (ManpowerTotal <= 0 && (!WorkStopped || string.IsNullOrWhiteSpace(SummaryNote))))
            throw new DomainRuleViolation("planning.daily_report_invalid");
        ArgumentNullException.ThrowIfNull(projectTimeZone);
        var local = TimeZoneInfo.ConvertTime(submittedAt, projectTimeZone);
        var localDate = DateOnly.FromDateTime(local.DateTime);
        IsLate = localDate > ReportDate ||
            (localDate == ReportDate && TimeOnly.FromDateTime(local.DateTime) > cutoff);
        SubmittedAt = submittedAt.ToUniversalTime();
        Status = "submitted";
    }

    public void Review(Guid actorId, bool returned, string? note)
    {
        if (Status == "locked")
            throw new DomainRuleViolation("planning.daily_report_locked");
        if (Status != "submitted" || actorId == Guid.Empty)
            throw new DomainRuleViolation("planning.daily_report_wrong_state");
        if ((returned && string.IsNullOrWhiteSpace(note)) || (note?.Trim().Length ?? 0) > 4000)
            throw new DomainRuleViolation("planning.reason_required");
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ReviewedBy = actorId;
        Status = returned ? "returned" : "reviewed";
    }

    /// <summary>
    /// Reopens a reviewed or locked report for correction. Locked reports are re-opened on
    /// purpose so a later review can correct a late submission after the lock job ran.
    /// </summary>
    public void Reopen(Guid actorId, string? note)
    {
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("planning.daily_report_invalid");
        if (Status is not ("locked" or "reviewed"))
            throw new DomainRuleViolation("planning.daily_report_wrong_state");
        if ((note?.Trim().Length ?? 0) > 4000)
            throw new DomainRuleViolation("planning.daily_report_invalid");
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ReviewedBy = actorId;
        LockedAt = null;
        Status = "returned";
    }

    /// <summary>
    /// Locks a report after its day-D+1 lock hour. Locking is idempotent because the scheduled
    /// job may retry a batch after a partial failure.
    /// </summary>
    public void Lock(DateTimeOffset lockedAt)
    {
        if (Status == "locked")
            return;
        if (lockedAt == default)
            throw new DomainRuleViolation("planning.daily_report_invalid");
        LockedAt = lockedAt.ToUniversalTime();
        Status = "locked";
    }

    private static DailyReportEquipment[] ValidateEquipment(IReadOnlyCollection<DailyReportEquipment> items)
    {
        if (items.Count > MaxStructuredItems) throw Invalid();
        var result = items.ToArray();
        foreach (var item in result)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Name) || item.Name.Trim().Length > 100 ||
                item.Quantity < 0 || item.Hours is < 0 or > 24)
                throw Invalid();
        }
        return result;
    }

    private static DailyReportDelivery[] ValidateDeliveries(IReadOnlyCollection<DailyReportDelivery> items)
    {
        if (items.Count > MaxStructuredItems) throw Invalid();
        var result = items.ToArray();
        foreach (var item in result)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Description) ||
                item.Description.Trim().Length > 500 || item.Quantity <= 0 || item.Quantity > 99_999_999_999_999.9999m ||
                decimal.Round(item.Quantity, 4) != item.Quantity || string.IsNullOrWhiteSpace(item.UnitCode) ||
                item.UnitCode.Trim().Length > 32 || item.MaterialId == Guid.Empty ||
                item.GoodsReceiptId == Guid.Empty)
                throw Invalid();
        }
        return result;
    }

    private static DailyReportVisitor[] ValidateVisitors(IReadOnlyCollection<DailyReportVisitor> items)
    {
        if (items.Count > MaxStructuredItems) throw Invalid();
        var result = items.ToArray();
        foreach (var item in result)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Name) || item.Name.Trim().Length > 100 ||
                (item.Organization?.Trim().Length ?? 0) > 200 || (item.Purpose?.Trim().Length ?? 0) > 500 ||
                item.Count < 0)
                throw Invalid();
        }
        return result;
    }

    private static DailyReportBlocker[] ValidateBlockers(IReadOnlyCollection<DailyReportBlocker> items)
    {
        if (items.Count > MaxStructuredItems) throw Invalid();
        var result = items.ToArray();
        foreach (var item in result)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Description) ||
                item.Description.Trim().Length > 500 ||
                (item.Severity is not (null or "low" or "medium" or "high")))
                throw Invalid();
        }
        return result;
    }

    private static DailyReportQuantityLine[] ValidateQuantityLines(
        IReadOnlyCollection<DailyReportQuantityLine> items)
    {
        if (items.Count > MaxStructuredItems) throw Invalid();
        var result = items.ToArray();
        if (result.Where(x => x is not null).Select(x => x.ActivityId).Distinct().Count() != result.Length)
            throw Invalid();
        foreach (var item in result)
        {
            if (item is null || item.ActivityId == Guid.Empty || item.QuantityDone <= 0 ||
                item.QuantityDone > 99_999_999_999_999.9999m || decimal.Round(item.QuantityDone, 4) != item.QuantityDone ||
                (item.UnitCode?.Trim().Length ?? 0) > 32)
                throw Invalid();
        }
        return result;
    }

    private static T[] Read<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static DomainRuleViolation Invalid() => new("planning.daily_report_invalid");
}
