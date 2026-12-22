using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Settings;
using Construction.Planning.Core.Domain.Settings;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Planning.Infrastructure.Settings;

public sealed class PlanningSettingsService(
    PlanningDbContext db,
    ITenantContext tenant,
    IProjectContext projects,
    IConfiguration configuration) : IPlanningSettingsService
{
    public async Task<PlanningSettingsDto> GetEffectiveAsync(Guid projectId, CancellationToken ct = default)
    {
        var row = await db.Settings.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct)
            .ConfigureAwait(false);
        return row is null ? Defaults(projectId) : ToDto(row);
    }

    public async Task<Result<PlanningSettingsDto>> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, false, PlanningPermissions.ScheduleView, ct)
            .ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<PlanningSettingsDto>(access.Error);
        return Result.Success(await GetEffectiveAsync(projectId, ct).ConfigureAwait(false));
    }

    public async Task<Result<PlanningSettingsDto>> UpdateAsync(Guid actorId, Guid projectId,
        uint? expectedRowVersion, UpdatePlanningSettingsRequest request, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, true, PlanningPermissions.ScheduleManage, ct)
            .ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<PlanningSettingsDto>(access.Error);
        if (!tenant.HasTenant) return Result.Failure<PlanningSettingsDto>(Invalid("planning.settings_invalid"));

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var row = await db.Settings.SingleOrDefaultAsync(x => x.ProjectId == projectId, ct)
                .ConfigureAwait(false);
            if (expectedRowVersion is not null &&
                !(row is null && expectedRowVersion == 0) &&
                (row is null || row.RowVersion != expectedRowVersion))
                return Result.Failure<PlanningSettingsDto>(Error.PreconditionFailed(
                    "concurrency.precondition_failed", "The settings have changed."));
            if (row is null)
            {
                row = PlanningSettings.Create(Guid.CreateVersion7(), tenant.Current, projectId,
                    request.TimeZone, request.DailyReportLockHour, request.ProgressAllowOver100,
                    request.VerificationRequired, request.PhotoRequiredForProgress,
                    request.PhotoRequiredMinDeltaPct);
                db.Settings.Add(row);
            }
            else
            {
                row.Update(request.TimeZone, request.DailyReportLockHour, request.ProgressAllowOver100,
                    request.VerificationRequired, request.PhotoRequiredForProgress,
                    request.PhotoRequiredMinDeltaPct);
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(row));
        }
        catch (DomainRuleViolation exception)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PlanningSettingsDto>(Invalid(exception.Code));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PlanningSettingsDto>(Error.PreconditionFailed(
                "concurrency.precondition_failed", "The settings were created concurrently."));
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PlanningSettingsDto>(Error.PreconditionFailed(
                "concurrency.precondition_failed", "The settings have changed."));
        }
    }

    private PlanningSettingsDto Defaults(Guid projectId)
    {
        var configuredTimeZone = configuration["Planning:TimeZone"];
        var timeZone = string.IsNullOrWhiteSpace(configuredTimeZone)
            ? PlanningSettings.DefaultTimeZone
            : configuredTimeZone.Trim();
        var lockHour = int.TryParse(configuration["Planning:DailyReportLockHour"], out var parsed) &&
                       parsed is >= 0 and <= 23
            ? parsed
            : PlanningSettings.DefaultDailyReportLockHour;
        var allowOver100 = bool.TryParse(configuration["Planning:ProgressAllowOver100"], out var parsedOver100) &&
                            parsedOver100;
        var verificationRequired = !bool.TryParse(configuration["Planning:VerificationRequired"], out var parsedVerification) ||
                                   parsedVerification;
        var photoRequired = !bool.TryParse(configuration["Planning:PhotoRequiredForProgress"], out var parsedPhoto) ||
                            parsedPhoto;
        var photoThreshold = decimal.TryParse(configuration["Planning:PhotoRequiredMinDeltaPct"],
            System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture,
            out var parsedThreshold) && parsedThreshold is >= 0m and <= 100m
            ? parsedThreshold
            : PlanningSettings.DefaultPhotoRequiredMinDeltaPct;
        return new PlanningSettingsDto(projectId, timeZone, lockHour, 0, allowOver100,
            verificationRequired, photoRequired, photoThreshold);
    }

    private static PlanningSettingsDto ToDto(PlanningSettings row) =>
        new(row.ProjectId, row.TimeZone, row.DailyReportLockHour, row.RowVersion, row.ProgressAllowOver100,
            row.VerificationRequired, row.PhotoRequiredForProgress, row.PhotoRequiredMinDeltaPct);

    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
}
