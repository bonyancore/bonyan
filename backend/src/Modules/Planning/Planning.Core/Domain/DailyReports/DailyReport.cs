using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.DailyReports;

public sealed class DailyReport : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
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
    public bool IsLate { get; private set; }
    public string Status { get; private set; } = default!;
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

    public void Edit(Guid actorId, string? weather, int manpowerTotal, bool workStopped, string? summaryNote)
    {
        if (actorId != AuthorId || Status is not ("draft" or "returned"))
            throw new DomainRuleViolation("planning.daily_report_locked");
        if (manpowerTotal < 0 || (weather?.Trim().Length ?? 0) > 16 || (summaryNote?.Trim().Length ?? 0) > 4000)
            throw new DomainRuleViolation("planning.daily_report_invalid");
        Weather = string.IsNullOrWhiteSpace(weather) ? null : weather.Trim();
        ManpowerTotal = manpowerTotal;
        WorkStopped = workStopped;
        SummaryNote = string.IsNullOrWhiteSpace(summaryNote) ? null : summaryNote.Trim();
    }

    public void Submit(Guid actorId, DateTimeOffset submittedAt, TimeZoneInfo projectTimeZone,
        TimeOnly cutoff)
    {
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
        if (Status != "submitted" || actorId == Guid.Empty)
            throw new DomainRuleViolation("planning.daily_report_wrong_state");
        if ((returned && string.IsNullOrWhiteSpace(note)) || (note?.Trim().Length ?? 0) > 4000)
            throw new DomainRuleViolation("planning.reason_required");
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ReviewedBy = actorId;
        Status = returned ? "returned" : "reviewed";
    }
}
