using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

internal sealed class ProjectService(
    CoreDbContext db,
    IOutbox outbox,
    ICorePlatformGateway platform,
    IClock clock,
    ITenantContext tenantContext) : IProjectService
{
    public async Task<Result<ProjectSummary>> CreateAsync(
        Guid actorId,
        CreateProjectRequest request,
        CancellationToken ct = default)
    {
        // Validate input
        var validation = ValidateCreate(actorId, request);
        if (validation is not null)
        {
            return Result.Failure<ProjectSummary>(validation);
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var tenantId = tenantContext.Current;
        var projectId = Guid.CreateVersion7();
        
        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            // Allocate project number from PRJ series
            var projectCode = db.Database.IsRelational()
                ? await platform.AllocateProjectNumberAsync(
                    db.Database.GetDbConnection(),
                    transaction.GetDbTransaction(),
                    projectId,
                    ct)
                    .ConfigureAwait(false)
                : await platform.AllocateProjectNumberAsync(
                    null!,
                    null!,
                    projectId,
                    ct)
                    .ConfigureAwait(false);

            // Create project aggregate
            var projectType = ProjectEnumExtensions.ParseProjectType(request.ProjectType);
            var project = Project.Create(
                projectId,
                tenantId,
                projectCode,
                request.NameAr,
                projectType,
                request.ContractCurrency,
                request.NameEn,
                request.ClientPartyId,
                request.PlannedStartDate,
                request.PlannedEndDate);

            project.CreatedAt = clock.UtcNow.UtcDateTime;
            project.CreatedBy = actorId;
            project.UpdatedAt = clock.UtcNow.UtcDateTime;
            project.UpdatedBy = actorId;

            // Publish integration event inside the same transaction/unit-of-work as the entity save
            await outbox.PublishAsync(
                new ProjectCreatedV1(
                    ProjectId: project.Id,
                    Code: project.Code,
                    NameAr: project.NameAr,
                    ProjectType: project.ProjectType.ToDbValue(),
                    ContractCurrency: project.ContractCurrency,
                    ClientPartyId: project.ClientPartyId,
                    Status: project.Status.ToDbValue(),
                    Origin: project.OriginType.ToDbValue()),
                projectId: project.Id,
                actorId: actorId,
                cancellationToken: ct)
                .ConfigureAwait(false);

            // Save to database (atomically commits both project and outbox message)
            db.Projects.Add(project);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            // Commit transaction
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            // Return project summary
            return Result.Success(ToSummary(project));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Validation(
                CoreErrorCodes.ProjectNameRequired, ex.Message));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Failure(
                "core.project_creation_failed", $"Project creation failed: {ex.Message}"));
        }
    }

    public async Task<Result<ProjectSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(
                "core.project_id_invalid", "Project ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var project = await db.Projects
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id, ct)
            .ConfigureAwait(false);

        return project is null
            ? Result.Failure<ProjectSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."))
            : Result.Success(ToSummary(project));
    }

    public async Task<Result<ProjectSummary>> ActivateAsync(
        Guid id,
        Guid actorId,
        ActivateProjectRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(
                "core.project_identity_invalid", "Project or actor ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var project = await db.Projects
            .SingleOrDefaultAsync(p => p.Id == id, ct)
            .ConfigureAwait(false);

        if (project is null)
        {
            return Result.Failure<ProjectSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        if (expectedRowVersion.HasValue && project.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({project.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            // TODO: BR-COR-15/16 readiness checks will be implemented in COR-104
            // Currently activating without readiness checks (Known Gap)
            
            project.Activate(request.ActualStartDate, clock.UtcNow);
            project.UpdatedAt = clock.UtcNow.UtcDateTime;
            project.UpdatedBy = actorId;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(project));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Failure(
                "core.project_activation_failed", $"Project activation failed: {ex.Message}"));
        }
    }

    public async Task<Result<ProjectSummary>> HoldAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, actorId, expectedRowVersion, p => p.Hold(reason), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, null, expectedRowVersion, p => p.Resume(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> BeginClosingAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, null, expectedRowVersion, p => p.BeginClosing(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> CloseAsync(
        Guid id, Guid actorId, DateOnly actualEndDate, string? reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, actorId, expectedRowVersion, p => p.Close(actualEndDate, clock.UtcNow, reason), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> ReopenAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, actorId, expectedRowVersion, p => p.Reopen(reason), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> CancelAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, null, expectedRowVersion, p => p.Cancel(), ct)
            .ConfigureAwait(false);
    }

    private async Task<Result<ProjectSummary>> ExecuteLifecycleAction(
        Guid projectId,
        Guid? actorId,
        uint? expectedRowVersion,
        Action<Project> action,
        CancellationToken ct)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(
                "core.project_id_invalid", "Project ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var project = await db.Projects
            .SingleOrDefaultAsync(p => p.Id == projectId, ct)
            .ConfigureAwait(false);

        if (project is null)
        {
            return Result.Failure<ProjectSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        if (expectedRowVersion.HasValue && project.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({project.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            action(project);
            
            if (actorId.HasValue)
            {
                project.UpdatedAt = clock.UtcNow.UtcDateTime;
                project.UpdatedBy = actorId.Value;
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(project));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProjectSummary>(Error.Failure(
                "core.project_action_failed", $"Project action failed: {ex.Message}"));
        }
    }

    private static Error? ValidateCreate(Guid actorId, CreateProjectRequest request)
    {
        if (actorId == Guid.Empty)
        {
            return Error.Validation("core.actor_id_invalid", "Actor ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(request.NameAr))
        {
            return Error.Validation(CoreErrorCodes.ProjectNameRequired, "Arabic project name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.ContractCurrency))
        {
            return Error.Validation(CoreErrorCodes.CurrencyUnknown, "Contract currency is required.");
        }

        // Validate dates if both are provided
        if (request.PlannedStartDate.HasValue && request.PlannedEndDate.HasValue)
        {
            if (request.PlannedEndDate.Value < request.PlannedStartDate.Value)
            {
                return Error.Validation(CoreErrorCodes.ProjectDatesInvalid, 
                    "Planned end date must be after planned start date.");
            }
        }

        return null;
    }

    private static ProjectSummary ToSummary(Project project) => new(
        Id: project.Id,
        Code: project.Code,
        NameAr: project.NameAr,
        NameEn: project.NameEn,
        Status: project.Status.ToDbValue(),
        ProjectType: project.ProjectType.ToDbValue(),
        ContractCurrency: project.ContractCurrency,
        ClientPartyId: project.ClientPartyId,
        PlannedStartDate: project.PlannedStartDate,
        PlannedEndDate: project.PlannedEndDate,
        OriginType: project.OriginType.ToDbValue(),
        RowVersion: project.RowVersion);
}
