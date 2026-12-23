using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Settings;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class FiscalCalendarService(
    CoreDbContext db,
    ITenantContext tenantContext,
    IClock clock,
    ReferenceUsageChecker usageChecker) : IFiscalCalendarService, IFiscalCalendar
{
    public async Task<IReadOnlyList<FiscalYearDto>> ListYearsAsync(CancellationToken ct = default)
    {
        var years = await db.FiscalYears
            .Include(y => y.Periods)
            .AsNoTracking()
            .OrderBy(y => y.YearLabel)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return years.Select(ToDto).ToArray();
    }

    public async Task<Result<FiscalYearDto>> CreateYearAsync(CreateFiscalYearRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var existingYears = await db.FiscalYears
            .AsNoTracking()
            .OrderBy(y => y.StartDate)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (existingYears.Any(y => y.YearLabel == request.YearLabel ||
                                   (request.StartDate <= y.EndDate && request.EndDate >= y.StartDate)))
        {
            return Result.Failure<FiscalYearDto>(
                Error.Conflict(CoreErrorCodes.FiscalYearOverlap, "Fiscal year overlaps an existing fiscal year."));
        }

        var prev = existingYears.LastOrDefault(y => y.EndDate < request.StartDate);
        if (prev is not null && prev.EndDate.AddDays(1) != request.StartDate)
        {
            return Result.Failure<FiscalYearDto>(
                Error.Validation(CoreErrorCodes.FiscalYearGap, "Fiscal year must start immediately after the previous fiscal year."));
        }

        var next = existingYears.FirstOrDefault(y => y.StartDate > request.EndDate);
        if (next is not null && request.EndDate.AddDays(1) != next.StartDate)
        {
            return Result.Failure<FiscalYearDto>(
                Error.Validation(CoreErrorCodes.FiscalYearGap, "Fiscal year must end immediately before the next fiscal year."));
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var fy = FiscalYear.Create(
            Guid.CreateVersion7(),
            tenantContext.Current,
            request.YearLabel,
            request.StartDate,
            request.EndDate,
            today);

        if (request.GeneratePeriods)
        {
            fy.GenerateMonthlyPeriods(request.IncludeAdjustmentPeriod);
        }

        db.FiscalYears.Add(fy);
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        outbox.Publish(new FiscalYearCreatedV1(fy.Id, fy.YearLabel, fy.StartDate, fy.EndDate));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(fy));
    }

    public async Task<Result> DeleteYearAsync(Guid id, CancellationToken ct = default)
    {
        var fy = await db.FiscalYears
            .Include(y => y.Periods)
            .SingleOrDefaultAsync(y => y.Id == id, ct)
            .ConfigureAwait(false);

        if (fy is null)
        {
            return Result.Failure(Error.NotFound(CoreErrorCodes.FiscalYearNotFound, "Fiscal year not found."));
        }

        foreach (var period in fy.Periods)
        {
            var usage = await usageChecker.CheckAsync("fiscal_period", period.Id, ct).ConfigureAwait(false);
            if (usage.IsFailure)
            {
                return Result.Failure(usage.Error);
            }
            if (usage.Value.Sum(u => u.UsageCount) > 0)
            {
                return Result.Failure(Error.Conflict(CoreErrorCodes.FiscalYearInUse, "Fiscal year periods are in use and cannot be deleted."));
            }
        }

        db.FiscalYears.Remove(fy);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<FiscalYearDto>> GeneratePeriodsAsync(
        Guid yearId,
        bool includeAdjustmentPeriod = false,
        CancellationToken ct = default)
    {
        var fy = await db.FiscalYears
            .Include(y => y.Periods)
            .SingleOrDefaultAsync(y => y.Id == yearId, ct)
            .ConfigureAwait(false);

        if (fy is null)
        {
            return Result.Failure<FiscalYearDto>(
                Error.NotFound(CoreErrorCodes.FiscalYearNotFound, "Fiscal year not found."));
        }

        var hadPeriods = fy.Periods.Count > 0;
        var periods = fy.GenerateMonthlyPeriods(includeAdjustmentPeriod);
        if (!hadPeriods)
        {
            db.FiscalPeriods.AddRange(periods);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(ToDto(fy));
    }

    public async Task<IReadOnlyList<FiscalPeriodDto>> ListPeriodsAsync(int? yearLabel = null, CancellationToken ct = default)
    {
        if (yearLabel.HasValue)
        {
            return await PeriodsOfYearAsync(yearLabel.Value, ct).ConfigureAwait(false);
        }

        var periods = await db.FiscalPeriods
            .AsNoTracking()
            .OrderBy(p => p.StartDate)
            .ThenBy(p => p.PeriodNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return periods.Select(ToPeriodDto).ToArray();
    }

    public async Task<Result<FiscalPeriodDto>> PeriodOfAsync(DateOnly date, CancellationToken ct = default)
    {
        var period = await db.FiscalPeriods
            .AsNoTracking()
            .Where(p => p.StartDate <= date && p.EndDate >= date && p.PeriodNo <= 12)
            .OrderBy(p => p.PeriodNo)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (period is null)
        {
            return Result.Failure<FiscalPeriodDto>(
                Error.NotFound(CoreErrorCodes.FiscalPeriodMissing, $"No fiscal period covers {date:yyyy-MM-dd}."));
        }

        return Result.Success(ToPeriodDto(period));
    }

    public async Task<int?> YearOfAsync(DateOnly date, CancellationToken ct = default)
    {
        var fy = await db.FiscalYears
            .AsNoTracking()
            .Where(y => y.StartDate <= date && y.EndDate >= date)
            .Select(y => (int?)y.YearLabel)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return fy;
    }

    public async Task<IReadOnlyList<FiscalPeriodDto>> PeriodsOfYearAsync(int yearLabel, CancellationToken ct = default)
    {
        var fy = await db.FiscalYears
            .Include(y => y.Periods)
            .AsNoTracking()
            .SingleOrDefaultAsync(y => y.YearLabel == yearLabel, ct)
            .ConfigureAwait(false);

        if (fy is null)
        {
            return Array.Empty<FiscalPeriodDto>();
        }

        return fy.Periods.OrderBy(p => p.PeriodNo).Select(ToPeriodDto).ToArray();
    }

    private static FiscalYearDto ToDto(FiscalYear fy) => new(
        fy.Id,
        fy.YearLabel,
        fy.StartDate,
        fy.EndDate,
        fy.Status,
        fy.Periods.OrderBy(p => p.PeriodNo).Select(ToPeriodDto).ToArray());

    private static FiscalPeriodDto ToPeriodDto(FiscalPeriod p) => new(
        p.Id,
        p.FiscalYearId,
        p.PeriodNo,
        p.StartDate,
        p.EndDate,
        p.NameAr,
        p.NameEn);
}
