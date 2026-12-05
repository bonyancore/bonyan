using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Progress;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Progress;

public sealed class WorkPackageStageService(PlanningDbContext db, IProjectContext projects,
    IWorkPackageDirectory workPackages, ITenantContext tenant) : IWorkPackageStageService
{
    public async Task<Result<IReadOnlyList<WorkPackageStageDto>>> GetAsync(Guid projectId, Guid workPackageId, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, false, PlanningPermissions.ProgressView, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(access.Error);
        var wp = await workPackages.FindAsync(projectId, workPackageId, ct).ConfigureAwait(false);
        if (wp is null) return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(NotFound());
        var rows = await db.WorkPackageStages.AsNoTracking().Where(x => x.WorkPackageId == workPackageId)
            .OrderBy(x => x.StageNo).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<WorkPackageStageDto>>(rows.Select(ToDto).ToArray());
    }

    public async Task<Result<IReadOnlyList<WorkPackageStageDto>>> ConfigureAsync(Guid projectId, Guid workPackageId,
        ConfigureWorkPackageStagesInput input, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, true, PlanningPermissions.ProgressConfigManage, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(access.Error);
        var wp = await workPackages.FindAsync(projectId, workPackageId, ct).ConfigureAwait(false);
        if (wp is null || wp.ProgressMethod != "stage" || wp.Status is not ("planned" or "active"))
            return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(Invalid("planning.activity_reference_invalid"));
        if (input.Stages is null || input.Stages.Count is < 1 or > 50 ||
            input.Stages.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > 200 ||
                x.WeightPct <= 0 || x.WeightPct > 100 || decimal.Round(x.WeightPct, 4) != x.WeightPct) ||
            input.Stages.Sum(x => x.WeightPct) != 100m ||
            input.Stages.Select(x => x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != input.Stages.Count)
            return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(Invalid("planning.stage_weights_invalid"));

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            if (await LockWorkPackageAsync(workPackageId, projectId, ct).ConfigureAwait(false) != workPackageId)
                return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(NotFound());
            // Stage definitions are immutable once a progress record exists, including a rejected record,
            // so historic entries always retain the same stage meaning and weights.
            if (await db.ProgressEntries.AnyAsync(x => x.WorkPackageId == workPackageId, ct).ConfigureAwait(false))
                return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(Error.Conflict(
                    "planning.stage_configuration_frozen", PlanningErrorCodes.English("planning.stage_configuration_frozen")));
            var existing = await db.WorkPackageStages.Where(x => x.WorkPackageId == workPackageId).ToListAsync(ct).ConfigureAwait(false);
            db.WorkPackageStages.RemoveRange(existing);
            var stages = input.Stages.Select((x, index) => WorkPackageStage.Create(Guid.CreateVersion7(),
                tenant.Current, projectId, workPackageId, index + 1, x.Name, x.WeightPct)).ToArray();
            db.WorkPackageStages.AddRange(stages);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success<IReadOnlyList<WorkPackageStageDto>>(stages.Select(ToDto).ToArray());
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<IReadOnlyList<WorkPackageStageDto>>(Invalid(ex.Code));
        }
    }

    private Task<Guid> LockWorkPackageAsync(Guid id, Guid projectId, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM core.work_packages WHERE id = {id} AND project_id = {projectId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    private static WorkPackageStageDto ToDto(WorkPackageStage x) => new(x.Id, x.WorkPackageId, x.StageNo, x.Name, x.WeightPct);
    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
    private static Error NotFound() => Error.NotFound("planning.work_package_not_found", "The work package was not found.");
}
