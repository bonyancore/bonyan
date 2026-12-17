using System.Globalization;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class FiscalYear : ITenantScopedEntity, IAuditableEntity
{
    public static readonly string[] ValidStatuses = ["planned", "current", "past"];

    private FiscalYear() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public int YearLabel { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public string Status { get; private set; } = "planned";

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public ICollection<FiscalPeriod> Periods { get; private set; } = new List<FiscalPeriod>();

    public static FiscalYear Create(
        Guid id,
        TenantId tenantId,
        int yearLabel,
        DateOnly startDate,
        DateOnly endDate,
        DateOnly? today = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();
        if (endDate < startDate)
        {
            throw new ArgumentException("EndDate cannot precede StartDate.", nameof(endDate));
        }

        var fy = new FiscalYear
        {
            Id = id,
            TenantId = tenantId,
            YearLabel = yearLabel,
            StartDate = startDate,
            EndDate = endDate
        };
        fy.RefreshStatus(today ?? startDate);
        return fy;
    }

    public void RefreshStatus(DateOnly today)
    {
        if (today < StartDate)
        {
            Status = "planned";
        }
        else if (today > EndDate)
        {
            Status = "past";
        }
        else
        {
            Status = "current";
        }
    }

    /// <summary>
    /// BR-COR-07: generates 12 monthly periods inside the year and an optional period 13 adjustment
    /// matching the end date of period 12.
    /// </summary>
    public IReadOnlyList<FiscalPeriod> GenerateMonthlyPeriods(bool includeAdjustmentPeriod = false)
    {
        if (Periods.Count > 0)
        {
            return Periods.OrderBy(p => p.PeriodNo).ToArray();
        }

        var arCulture = CultureInfo.GetCultureInfo("ar-EG");
        var enCulture = CultureInfo.GetCultureInfo("en-US");

        var cursor = StartDate;
        for (var periodNo = 1; periodNo <= 12 && cursor <= EndDate; periodNo++)
        {
            var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
            var periodEnd = periodNo == 12 || monthEnd > EndDate ? EndDate : monthEnd;

            var nameAr = cursor.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", arCulture);
            var nameEn = cursor.ToDateTime(TimeOnly.MinValue).ToString("MMM yyyy", enCulture);

            var period = FiscalPeriod.Create(
                Guid.CreateVersion7(), TenantId, Id, periodNo, cursor, periodEnd, nameAr, nameEn);
            Periods.Add(period);

            cursor = periodEnd.AddDays(1);
        }

        if (includeAdjustmentPeriod && Periods.Count > 0)
        {
            var p12 = Periods.OrderBy(p => p.PeriodNo).Last();
            var p13 = FiscalPeriod.Create(
                Guid.CreateVersion7(),
                TenantId,
                Id,
                13,
                p12.EndDate,
                p12.EndDate,
                $"تسوية {YearLabel}",
                $"Adj {YearLabel}");
            Periods.Add(p13);
        }

        return Periods.OrderBy(p => p.PeriodNo).ToArray();
    }
}

public sealed class FiscalPeriod : ITenantScopedEntity, IAuditableEntity
{
    private FiscalPeriod() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid FiscalYearId { get; private set; }
    public int PeriodNo { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static FiscalPeriod Create(
        Guid id,
        TenantId tenantId,
        Guid fiscalYearId,
        int periodNo,
        DateOnly startDate,
        DateOnly endDate,
        string nameAr,
        string nameEn)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();
        if (periodNo < 1 || periodNo > 13)
        {
            throw new ArgumentOutOfRangeException(nameof(periodNo), "PeriodNo must be 1-13.");
        }
        if (endDate < startDate)
        {
            throw new ArgumentException("EndDate cannot precede StartDate.", nameof(endDate));
        }

        return new FiscalPeriod
        {
            Id = id,
            TenantId = tenantId,
            FiscalYearId = fiscalYearId,
            PeriodNo = periodNo,
            StartDate = startDate,
            EndDate = endDate,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim()
        };
    }
}
