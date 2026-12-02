using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

internal sealed class WorkPackageService(
    CoreDbContext db,
    IOutbox outbox,
    IClock clock,
    ITenantContext tenantContext) : IWorkPackageService
{
    public async Task<Result<WorkPackageSummary>> CreateAsync(
        Guid actorId,
        CreateWorkPackageRequest request,
        CancellationToken ct = default)
    {
        // Validate input
        var validation = ValidateCreate(actorId, request);
        if (validation is not null)
        {
            return Result.Failure<WorkPackageSummary>(validation);
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<WorkPackageSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        // Verify project exists
        var projectExists = await db.Projects
            .AnyAsync(p => p.Id == request.ProjectId, ct)
            .ConfigureAwait(false);

        if (!projectExists)
        {
            return Result.Failure<WorkPackageSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Parent project not found."));
        }

        var tenantId = tenantContext.Current;
        var workPackageId = Guid.CreateVersion7();
        
        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            // Generate work package code (format: ProjectCode-WP-001)
            // Note: This is a simplified version. Real implementation might need numbering series.
            var project = await db.Projects
                .AsNoTracking()
                .SingleAsync(p => p.Id == request.ProjectId, ct)
                .ConfigureAwait(false);

            var workPackageCount = await db.WorkPackages
                .CountAsync(wp => wp.ProjectId == request.ProjectId, ct)
                .ConfigureAwait(false);

            var workPackageCode = $"{project.Code}-WP-{workPackageCount + 1:D3}";

            // Parse enums
            if (!Enum.TryParse<ProgressMethod>(request.ProgressMethod, out var progressMethod))
            {
                return Result.Failure<WorkPackageSummary>(Error.Validation(
                    "core.progress_method_invalid", "Invalid progress method."));
            }

            // Create work package aggregate
            var workPackage = WorkPackage.Create(
                workPackageId,
                tenantId,
                request.ProjectId,
                request.TradeId,
                workPackageCode,
                request.NameAr,
                request.NameEn,
                progressMethod,
                request.IsTimeRelated,
                request.ZoneId,
                request.ParentId,
                request.DefaultUnitCode,
                request.ResponsibleUserId);

            workPackage.CreatedAt = clock.UtcNow;
            workPackage.CreatedBy = actorId;
            workPackage.UpdatedAt = clock.UtcNow;
            workPackage.UpdatedBy = actorId;

            // Save to database
            db.WorkPackages.Add(workPackage);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            // Publish integration event
            await outbox.PublishAsync(
                new WorkPackageCreatedV1(
                    WorkPackageId: workPackage.Id,
                    ProjectId: workPackage.ProjectId,
                    TradeId: workPackage.TradeId,
                    ZoneId: workPackage.ZoneId,
                    Code: workPackage.Code,
                    NameAr: workPackage.NameAr,
                    Status: workPackage.Status.ToString(),
                    ProgressMethod: workPackage.ProgressMethod.ToString(),
                    IsTimeRelated: workPackage.IsTimeRelated),
                ct)
                .ConfigureAwait(false);

            // Commit transaction
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            // Return work package summary
            return Result.Success(ToSummary(workPackage));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                CoreErrorCodes.WorkPackageNameRequired, ex.Message));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Internal(
                "core.work_package_creation_failed", $"Work package creation failed: {ex.Message}"));
        }
    }

    public async Task<Result<WorkPackageSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                "core.work_package_id_invalid", "Work package ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<WorkPackageSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var workPackage = await db.WorkPackages
            .AsNoTracking()
            .SingleOrDefaultAsync(wp => wp.Id == id, ct)
            .ConfigureAwait(false);

        return workPackage is null
            ? Result.Failure<WorkPackageSummary>(Error.NotFound(
                CoreErrorCodes.WorkPackageNotFound, "Work package not found."))
            : Result.Success(ToSummary(workPackage));
    }

    public async Task<Result<WorkPackageSummary>> ActivateAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Activate(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> HoldAsync(
        Guid id, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                CoreErrorCodes.WorkPackageReasonRequired, "Hold reason is required."));
        }

        return await ExecuteLifecycleAction(id, wp => wp.Hold(reason), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ResumeAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Resume(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> CompleteAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Complete(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ReopenAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Reopen(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ArchiveAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Archive(), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> UnarchiveAsync(Guid id, CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(id, wp => wp.Unarchive(), ct)
            .ConfigureAwait(false);
    }

    private async Task<Result<WorkPackageSummary>> ExecuteLifecycleAction(
        Guid workPackageId,
        Action<WorkPackage> action,
        CancellationToken ct)
    {
        if (workPackageId == Guid.Empty)
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                "core.work_package_id_invalid", "Work package ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<WorkPackageSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var workPackage = await db.WorkPackages
            .SingleOrDefaultAsync(wp => wp.Id == workPackageId, ct)
            .ConfigureAwait(false);

        if (workPackage is null)
        {
            return Result.Failure<WorkPackageSummary>(Error.NotFound(
                CoreErrorCodes.WorkPackageNotFound, "Work package not found."));
        }

        try
        {
            action(workPackage);
            workPackage.UpdatedAt = clock.UtcNow;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(workPackage));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Internal(
                "core.work_package_action_failed", $"Work package action failed: {ex.Message}"));
        }
    }

    private static Error? ValidateCreate(Guid actorId, CreateWorkPackageRequest request)
    {
        if (actorId == Guid.Empty)
        {
            return Error.Validation("core.actor_id_invalid", "Actor ID cannot be empty.");
        }

        if (request.ProjectId == Guid.Empty)
        {
            return Error.Validation("core.project_id_invalid", "Project ID cannot be empty.");
        }

        if (request.TradeId == Guid.Empty)
        {
            return Error.Validation("core.trade_id_invalid", "Trade ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(request.NameAr))
        {
            return Error.Validation(CoreErrorCodes.WorkPackageNameRequired, 
                "Arabic work package name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.NameEn))
        {
            return Error.Validation("core.work_package_name_en_required", 
                "English work package name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.ProgressMethod))
        {
            return Error.Validation("core.progress_method_required", 
                "Progress method is required.");
        }

        // Validate parent-child relationship
        if (request.ParentId.HasValue && request.ParentId.Value == Guid.Empty)
        {
            return Error.Validation("core.parent_id_invalid", 
                "Parent ID cannot be empty if provided.");
        }

        // Validate responsible user
        if (request.ResponsibleUserId.HasValue && request.ResponsibleUserId.Value == Guid.Empty)
        {
            return Error.Validation("core.responsible_user_id_invalid", 
                "Responsible user ID cannot be empty if provided.");
        }

        return null;
    }

    private static WorkPackageSummary ToSummary(WorkPackage workPackage) => new(
        Id: workPackage.Id,
        ProjectId: workPackage.ProjectId,
        TradeId: workPackage.TradeId,
        ZoneId: workPackage.ZoneId,
        ParentId: workPackage.ParentId,
        Code: workPackage.Code,
        NameAr: workPackage.NameAr,
        NameEn: workPackage.NameEn,
        Status: workPackage.Status.ToString(),
        ProgressMethod: workPackage.ProgressMethod.ToString(),
        IsTimeRelated: workPackage.IsTimeRelated,
        RowVersion: workPackage.RowVersion);
}