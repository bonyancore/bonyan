using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Application.DailyReports;
using Construction.Planning.Core.Domain.DailyReports;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Planning.Infrastructure.DailyReports;

public sealed class DailyReportService(
    PlanningDbContext db, ITenantContext tenant, IProjectContext projects,
    IPlanningNumberGateway numbers, IClock clock, IConfiguration configuration) : IDailyReportService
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
            report => report.Edit(actorId, request.Weather, request.ManpowerTotal, request.WorkStopped, request.SummaryNote),
            actorId, publish: false, ct);

    public Task<Result<DailyReportDto>> SubmitAsync(Guid actorId, Guid id, uint? version, CancellationToken ct = default) =>
        ChangeAsync(id, version, PlanningPermissions.DailyReportCreate,
            report => report.Submit(actorId, clock.UtcNow, ResolveTimeZone(), new TimeOnly(18, 0)),
            actorId, publish: true, ct);

    public Task<Result<DailyReportDto>> ReviewAsync(Guid actorId, Guid id, uint? version, bool returned,
        string? note, CancellationToken ct = default) =>
        ChangeAsync(id, version, PlanningPermissions.DailyReportReview,
            report => report.Review(actorId, returned, note), actorId, publish: false, ct);

    private async Task<Result<DailyReportDto>> ChangeAsync(Guid id, uint? version, string permission,
        Action<DailyReport> change, Guid actorId, bool publish, CancellationToken ct)
    {
        var report = await db.DailyReports.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (report is null) return Result.Failure<DailyReportDto>(NotFound());
        var access = await projects.EnsureAccessAsync(report.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<DailyReportDto>(access.Error);
        if (version is not null && version != report.RowVersion)
            return Result.Failure<DailyReportDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The report has changed."));
        try
        {
            change(report);
            if (publish)
                new EfOutboxWriter(db, tenant, clock).Publish(new DailyReportSubmittedV1(
                    report.Id, report.ReportNo, report.ReportDate, report.Weather!, report.WorkStopped,
                    report.ManpowerTotal, 0, 0, 0, report.IsLate, [], actorId), report.ProjectId, actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(report));
        }
        catch (DomainRuleViolation exception) { return Result.Failure<DailyReportDto>(Invalid(exception.Code)); }
        catch (DbUpdateConcurrencyException) { return Result.Failure<DailyReportDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The report has changed.")); }
    }

    private TimeZoneInfo ResolveTimeZone()
    {
        var id = configuration["Planning:TimeZone"] ?? "Africa/Cairo";
        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
    private static Error NotFound() => Error.NotFound("planning.daily_report_not_found", PlanningErrorCodes.English("planning.daily_report_not_found"));
    private static DailyReportDto ToDto(DailyReport x) => new(x.Id, x.ReportNo, x.ProjectId, x.ReportDate,
        x.AuthorId, x.Weather, x.ManpowerTotal, x.WorkStopped, x.SummaryNote, x.ReviewNote,
        x.Status, x.IsLate, x.SubmittedAt, x.ReviewedBy, x.RowVersion);
}
