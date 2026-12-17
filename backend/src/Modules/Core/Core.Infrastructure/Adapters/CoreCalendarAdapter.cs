using Construction.Core.Contracts.Queries;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

/// <summary>
/// BR-COR-09: computes project working-day rules from <c>core.company_settings.weekend_days</c>
/// and <c>core.holidays</c> (project scope overrides company scope).
/// </summary>
internal sealed class CoreCalendarAdapter(
    CoreDbContext db,
    ITenantContext tenantContext) : ICoreCalendar
{
    private static readonly ProjectCalendar Default = new(
        new HashSet<DayOfWeek> { DayOfWeek.Friday, DayOfWeek.Saturday },
        new HashSet<DateOnly>());

    public async Task<ProjectCalendar> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Default;
        }

        var weekendInts = await db.CompanySettings
            .AsNoTracking()
            .Select(s => s.WeekendDays)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        var weekend = new HashSet<DayOfWeek>();
        if (weekendInts is { Length: > 0 })
        {
            foreach (var isoDay in weekendInts)
            {
                // ISO 1..7 (Monday=1 .. Sunday=7) -> .NET DayOfWeek (Sunday=0, Monday=1 .. Saturday=6)
                weekend.Add(isoDay == 7 ? DayOfWeek.Sunday : (DayOfWeek)isoDay);
            }
        }
        else
        {
            weekend.Add(DayOfWeek.Friday);
            weekend.Add(DayOfWeek.Saturday);
        }

        var rows = await db.Holidays
            .AsNoTracking()
            .Where(h => h.Scope == "company" || (h.Scope == "project" && h.ProjectId == projectId))
            .OrderBy(h => h.Scope == "project" ? 1 : 0)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var holidays = new HashSet<DateOnly>();
        var workingOverrides = new HashSet<DateOnly>();

        foreach (var row in rows)
        {
            if (row.Kind == "working_day")
            {
                holidays.Remove(row.HolidayDate);
                workingOverrides.Add(row.HolidayDate);
            }
            else
            {
                workingOverrides.Remove(row.HolidayDate);
                holidays.Add(row.HolidayDate);
            }
        }

        return new ProjectCalendar(weekend, holidays, workingOverrides);
    }
}
