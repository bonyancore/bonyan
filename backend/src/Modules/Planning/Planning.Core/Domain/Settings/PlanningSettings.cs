using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Settings;

/// <summary>Per-project Planning runtime settings (daily report time zone and lock hour).</summary>
public sealed class PlanningSettings : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public const string DefaultTimeZone = "Africa/Cairo";
    public const int DefaultDailyReportLockHour = 10;

    private PlanningSettings() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string TimeZone { get; private set; } = DefaultTimeZone;
    public int DailyReportLockHour { get; private set; } = DefaultDailyReportLockHour;
    public bool ProgressAllowOver100 { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static PlanningSettings Create(Guid id, TenantId tenantId, Guid projectId, string timeZone,
        int dailyReportLockHour, bool progressAllowOver100 = false)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty)
            throw new DomainRuleViolation("planning.settings_invalid");
        var normalized = Validate(timeZone, dailyReportLockHour);
        return new PlanningSettings
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            TimeZone = normalized,
            DailyReportLockHour = dailyReportLockHour,
            ProgressAllowOver100 = progressAllowOver100
        };
    }

    public void Update(string timeZone, int dailyReportLockHour, bool progressAllowOver100 = false)
    {
        TimeZone = Validate(timeZone, dailyReportLockHour);
        DailyReportLockHour = dailyReportLockHour;
        ProgressAllowOver100 = progressAllowOver100;
    }

    private static string Validate(string? timeZone, int dailyReportLockHour)
    {
        if (dailyReportLockHour is < 0 or > 23)
            throw new DomainRuleViolation("planning.settings_lock_hour_invalid");
        var normalized = (timeZone ?? string.Empty).Trim();
        if (normalized.Length == 0 || normalized.Length > 100 || !IsKnownTimeZone(normalized))
            throw new DomainRuleViolation("planning.settings_time_zone_invalid");
        return normalized;
    }

    private static bool IsKnownTimeZone(string id)
    {
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
