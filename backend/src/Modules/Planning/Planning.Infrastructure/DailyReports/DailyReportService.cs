using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Application.DailyReports;
using Construction.Planning.Core.Application.Progress;
using Construction.Planning.Core.Application.Settings;
using Construction.Planning.Core.Domain.DailyReports;
using Construction.Planning.Core.Domain.Settings;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Planning.Infrastructure.DailyReports;

public sealed class DailyReportService(
    PlanningDbContext db, ITenantContext tenant, IProjectContext projects,
    IPlanningNumberGateway numbers, IClock clock, IPlanningSettingsService settings,
    IProgressEntryService progressEntries) : IDailyReportService
{
    public async Task<Result<DailyReportDto>> CreateAsync(Guid actorId, CreateDailyReportRequest request, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(request.ProjectId, true, PlanningPermissions.DailyReportCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<DailyReportDto>(access.Error);
        if (!tenant.HasTenant || actorId == Guid.Empty || request.ReportDate == default)
            return Result.Failure<DailyReportDto>(Invalid("planning.daily_report_invalid"));
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_DR", id, ct).ConfigureAwait(false);
            var report = DailyReport.Create(id, tenant.Current, request.ProjectId, request.ReportDate, actorId, number);
            db.DailyReports.Add(report);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(report));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<DailyReportDto>(Error.Conflict("planning.daily_report_exists", "A daily report already exists for this project and date."));
        }
        catch (DomainRuleViolation exception)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<DailyReportDto>(Invalid(exception.Code));
        }
    }

    public async Task<Result<DailyReportDto>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var report = await db.DailyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (report is null) return Result.Failure<DailyReportDto>(NotFound());
        var access = await projects.EnsureAccessAsync(report.ProjectId, false, PlanningPermissions.DailyReportView, ct).ConfigureAwait(false);
        return access.IsFailure ? Result.Failure<DailyReportDto>(access.Error) : Result.Success(ToDto(report));
    }

    public async Task<Result<IReadOnlyList<DailyReportDto>>> ListAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, false, PlanningPermissions.DailyReportView, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<IReadOnlyList<DailyReportDto>>(access.Error);
        var reports = await db.DailyReports.AsNoTracking().Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.ReportDate).ThenByDescending(x => x.Id).Take(100).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DailyReportDto>>(reports.Select(ToDto).ToArray());
    }

    public Task<Result<DailyReportDto>> EditAsync(Guid actorId, Guid id, uint? version,
        EditDailyReportRequest request, CancellationToken ct = default) =>
        ChangeAsync(id, version, PlanningPermissions.DailyReportCreate,
            report => { report.Edit(actorId, request.Weather, request.ManpowerTotal, request.WorkStopped,
                request.SummaryNote,
                request.Equipment is null ? report.Equipment : MapEquipment(request.Equipment),
                request.Deliveries is null ? report.Deliveries : MapDeliveries(request.Deliveries),
                request.Visitors is null ? report.Visitors : MapVisitors(request.Visitors),
                request.Blockers is null ? report.Blockers : MapBlockers(request.Blockers),
                request.QuantityLines is null ? report.QuantityLines : MapQuantityLines(request.QuantityLines)); return Task.CompletedTask; },
            actorId, ct);

    public async Task<Result<DailyReportDto>> SubmitAsync(Guid actorId, Guid id, uint? version, CancellationToken ct = default)
    {
        var report = await db.DailyReports.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (report is null) return Result.Failure<DailyReportDto>(NotFound());
        var access = await projects.EnsureAccessAsync(report.ProjectId, true, PlanningPermissions.DailyReportCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<DailyReportDto>(access.Error);
        if (version is not null && version != report.RowVersion)
            return Result.Failure<DailyReportDto>(PreconditionFailed());
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var effective = await settings.GetEffectiveAsync(report.ProjectId, ct).ConfigureAwait(false);
            report.Submit(actorId, clock.UtcNow, ResolveTimeZone(effective.TimeZone), new TimeOnly(18, 0));
            var lines = report.QuantityLines;
            if (lines.Count > 0)
            {
                var ids = lines.Select(x => x.ActivityId).Distinct().ToArray();
                var validIds = await db.Activities.AsNoTracking()
                    .Where(x => x.ProjectId == report.ProjectId && !x.IsDeleted && ids.Contains(x.Id))
                    .Select(x => x.Id).ToListAsync(ct).ConfigureAwait(false);
                if (validIds.Count != ids.Length)
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                    db.ChangeTracker.Clear();
                    return Result.Failure<DailyReportDto>(Invalid("planning.daily_report_invalid"));
                }
                foreach (var line in lines)
                {
                    var created = await progressEntries.CreateInTransactionAsync(actorId,
                        new CreateProgressEntryInput(line.ActivityId, report.ReportDate, line.QuantityDone,
                            line.UnitCode, null), ct).ConfigureAwait(false);
                    if (created.IsFailure)
                    {
                        await tx.RollbackAsync(ct).ConfigureAwait(false);
                        db.ChangeTracker.Clear();
                        return Result.Failure<DailyReportDto>(created.Error);
                    }
                }
            }
            new EfOutboxWriter(db, tenant, clock).Publish(BuildSubmittedEvent(report, actorId), report.ProjectId, actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(report));
        }
        catch (DomainRuleViolation exception) { await tx.RollbackAsync(ct).ConfigureAwait(false); db.ChangeTracker.Clear(); return Result.Failure<DailyReportDto>(Invalid(exception.Code)); }
        catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct).ConfigureAwait(false); db.ChangeTracker.Clear(); return Result.Failure<DailyReportDto>(PreconditionFailed()); }
    }

    public Task<Result<DailyReportDto>> ReviewAsync(Guid actorId, Guid id, uint? version, bool returned,
        string? note, CancellationToken ct = default) =>
        ChangeAsync(id, version, PlanningPermissions.DailyReportReview,
            report => { report.Review(actorId, returned, note); return Task.CompletedTask; }, actorId, ct);

    public Task<Result<DailyReportDto>> ReopenAsync(Guid actorId, Guid id, uint? version, string? note,
        CancellationToken ct = default) =>
        ChangeAsync(id, version, PlanningPermissions.DailyReportReview,
            report => { report.Reopen(actorId, note); return Task.CompletedTask; }, actorId, ct);

    public async Task<int> LockDueReportsAsync(CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return 0;
        var utcToday = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var pending = await db.DailyReports
            .Where(x => x.Status != "locked" && x.ReportDate <= utcToday)
            .OrderBy(x => x.ReportDate).ThenBy(x => x.Id)
            .Take(1000)
            .ToListAsync(ct).ConfigureAwait(false);
        if (pending.Count == 0) return 0;

        var projectIds = pending.Select(x => x.ProjectId).Distinct().ToArray();
        var configured = await db.Settings.AsNoTracking()
            .Where(x => projectIds.Contains(x.ProjectId))
            .ToDictionaryAsync(x => x.ProjectId, ct).ConfigureAwait(false);
        var locked = 0;
        foreach (var report in pending)
        {
            var effective = configured.TryGetValue(report.ProjectId, out var row)
                ? ToSettingsDto(row)
                : await settings.GetEffectiveAsync(report.ProjectId, ct).ConfigureAwait(false);
            var timeZone = ResolveTimeZone(effective.TimeZone);
            var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone);
            var localDate = DateOnly.FromDateTime(localNow.DateTime);
            var localTime = TimeOnly.FromDateTime(localNow.DateTime);
            var lockDate = report.ReportDate.AddDays(1);
            var due = localDate > lockDate ||
                      (localDate == lockDate && localTime >= new TimeOnly(effective.DailyReportLockHour, 0));
            if (!due) continue;
            report.Lock(clock.UtcNow);
            locked++;
        }
        if (locked > 0) await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return locked;
    }

    private async Task<Result<DailyReportDto>> ChangeAsync(Guid id, uint? version, string permission,
        Func<DailyReport, Task> change, Guid actorId, CancellationToken ct)
    {
        var report = await db.DailyReports.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (report is null) return Result.Failure<DailyReportDto>(NotFound());
        var access = await projects.EnsureAccessAsync(report.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<DailyReportDto>(access.Error);
        if (version is not null && version != report.RowVersion)
            return Result.Failure<DailyReportDto>(PreconditionFailed());
        try
        {
            await change(report).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(report));
        }
        catch (DomainRuleViolation exception) { return Result.Failure<DailyReportDto>(Invalid(exception.Code)); }
        catch (DbUpdateConcurrencyException) { return Result.Failure<DailyReportDto>(PreconditionFailed()); }
    }

    private static DailyReportSubmittedV1 BuildSubmittedEvent(DailyReport report, Guid submittedBy) =>
        new(report.Id, report.ReportNo, report.ReportDate, report.Weather!, report.WorkStopped,
            report.ManpowerTotal, report.QuantityLines.Count,
            report.Blockers.Count + (report.WorkStopped ? 1 : 0),
            PhotoCount: 0, report.IsLate,
            report.Deliveries.Select(x => new DailyReportDeliveryV1(x.MaterialId, x.Description, x.Quantity,
                x.UnitCode, x.GoodsReceiptId)).ToArray(), submittedBy);

    private static DailyReportEquipment[] MapEquipment(IReadOnlyList<DailyReportEquipmentInput> items) =>
        items.Select(x => new DailyReportEquipment(x.Name, x.Quantity, x.Hours)).ToArray();

    private static DailyReportDelivery[] MapDeliveries(IReadOnlyList<DailyReportDeliveryInput> items) =>
        items.Select(x => new DailyReportDelivery(x.MaterialId, x.Description, x.Quantity, x.UnitCode,
            x.GoodsReceiptId)).ToArray();

    private static DailyReportVisitor[] MapVisitors(IReadOnlyList<DailyReportVisitorInput> items) =>
        items.Select(x => new DailyReportVisitor(x.Name, x.Organization, x.Purpose, x.Count)).ToArray();

    private static DailyReportBlocker[] MapBlockers(IReadOnlyList<DailyReportBlockerInput> items) =>
        items.Select(x => new DailyReportBlocker(x.Description, x.Severity)).ToArray();

    private static DailyReportQuantityLine[] MapQuantityLines(IReadOnlyList<DailyReportQuantityLineInput> items) =>
        items.Select(x => new DailyReportQuantityLine(x.ActivityId, x.QuantityDone, x.UnitCode)).ToArray();

    private static TimeZoneInfo ResolveTimeZone(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id)
                ? PlanningSettings.DefaultTimeZone
                : id);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(PlanningSettings.DefaultTimeZone);
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(PlanningSettings.DefaultTimeZone);
        }
    }

    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
    private static Error NotFound() => Error.NotFound("planning.daily_report_not_found", PlanningErrorCodes.English("planning.daily_report_not_found"));
    private static Error PreconditionFailed() => Error.PreconditionFailed("concurrency.precondition_failed", "The report has changed.");
    private static PlanningSettingsDto ToSettingsDto(PlanningSettings row) =>
        new(row.ProjectId, row.TimeZone, row.DailyReportLockHour, row.RowVersion);
    private static DailyReportDto ToDto(DailyReport x) => new(x.Id, x.ReportNo, x.ProjectId, x.ReportDate,
        x.AuthorId, x.Weather, x.ManpowerTotal, x.WorkStopped, x.SummaryNote, x.ReviewNote,
        x.Status, x.IsLate, x.SubmittedAt, x.ReviewedBy, x.LockedAt, x.RowVersion,
        x.Equipment.Select(e => new DailyReportEquipmentInput(e.Name, e.Quantity, e.Hours)).ToArray(),
        x.Deliveries.Select(d => new DailyReportDeliveryInput(d.MaterialId, d.Description, d.Quantity, d.UnitCode,
            d.GoodsReceiptId)).ToArray(),
        x.Visitors.Select(v => new DailyReportVisitorInput(v.Name, v.Organization, v.Purpose, v.Count)).ToArray(),
        x.Blockers.Select(b => new DailyReportBlockerInput(b.Description, b.Severity)).ToArray(),
        x.QuantityLines.Select(q => new DailyReportQuantityLineInput(q.ActivityId, q.QuantityDone, q.UnitCode)).ToArray());
}
