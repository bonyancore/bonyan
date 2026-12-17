using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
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
    ITenantContext tenantContext,
    ReferenceUsageChecker? usageChecker = null) : IWorkPackageService
{
    private readonly ReferenceUsageChecker _usage = usageChecker ?? ReferenceUsageChecker.None;

    public async Task<IReadOnlyList<BulkWorkPackageResult>> CreateBulkAsync(
        Guid actorId,
        IReadOnlyList<CreateWorkPackageRequest> requests,
        CancellationToken ct = default)
    {
        var results = new List<BulkWorkPackageResult>(requests.Count);
        for (var index = 0; index < requests.Count; index++)
        {
            // Each item is its own transaction: one bad row does not undo the others.
            var created = await CreateAsync(actorId, requests[index], ct).ConfigureAwait(false);
            results.Add(created.IsSuccess
                ? new BulkWorkPackageResult(index, created.Value, null, null)
                : new BulkWorkPackageResult(index, null, created.Error.Code, created.Error.Message));

            // A failed item must not leave tracked rows behind for the next save.
            db.ChangeTracker.Clear();
        }

        return results;
    }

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
            var project = await db.Projects
                .AsNoTracking()
                .SingleAsync(p => p.Id == request.ProjectId, ct)
                .ConfigureAwait(false);

            var references = await ValidateReferences(request, ct).ConfigureAwait(false);
            if (references is not null)
            {
                return Result.Failure<WorkPackageSummary>(references);
            }

            // Serialise concurrent creates on the project row so two requests cannot read the same count
            // and allocate the same code (the unique index would reject one of them with a 409).
            if (db.Database.IsNpgsql())
            {
                await db.Database
                    .ExecuteSqlInterpolatedAsync($"SELECT 1 FROM core.projects WHERE id = {request.ProjectId} FOR UPDATE", ct)
                    .ConfigureAwait(false);
            }

            var workPackageCode = await AllocateCode(project, request, ct).ConfigureAwait(false);

            // Parse enums
            ProgressMethod progressMethod;
            try
            {
                progressMethod = WorkPackageEnumExtensions.ParseProgressMethod(request.ProgressMethod);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<WorkPackageSummary>(Error.Validation(
                    CoreErrorCodes.ProgressMethodInvalid, "Invalid progress method."));
            }

            // Create work package aggregate
            var workPackage = WorkPackage.Create(
                workPackageId,
                tenantId,
                request.ProjectId,
                project.Status,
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

            workPackage.CreatedAt = clock.UtcNow.UtcDateTime;
            workPackage.CreatedBy = actorId;
            workPackage.UpdatedAt = clock.UtcNow.UtcDateTime;
            workPackage.UpdatedBy = actorId;

            // Publish integration event inside the same transaction/unit-of-work as the entity save
            await outbox.PublishAsync(
                new WorkPackageCreatedV1(
                    WorkPackageId: workPackage.Id,
                    ProjectId: workPackage.ProjectId,
                    TradeId: workPackage.TradeId,
                    ZoneId: workPackage.ZoneId,
                    Code: workPackage.Code,
                    NameAr: workPackage.NameAr,
                    Status: workPackage.Status.ToDbValue(),
                    ProgressMethod: workPackage.ProgressMethod.ToDbValue(),
                    IsTimeRelated: workPackage.IsTimeRelated),
                projectId: workPackage.ProjectId,
                actorId: actorId,
                cancellationToken: ct)
                .ConfigureAwait(false);

            // Save to database (atomically commits both work package and outbox message)
            db.WorkPackages.Add(workPackage);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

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
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result.Failure<WorkPackageSummary>(DuplicateError());
        }
    }

    public async Task<Result<WorkPackageCostCodesResponse>> SetCostCodesAsync(
        Guid id,
        Guid actorId,
        SetWorkPackageCostCodesRequest request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<WorkPackageCostCodesResponse>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var ids = (request.CostCodeIds ?? []).Distinct().ToArray();
        if (request.DefaultCostCodeId is { } defaultId && !ids.Contains(defaultId))
        {
            return Result.Failure<WorkPackageCostCodesResponse>(Error.Validation(
                CoreErrorCodes.CostCodeNotAllowedForWorkPackage, "The default cost code must be one of the list."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var workPackage = await db.WorkPackages.SingleOrDefaultAsync(w => w.Id == id, ct).ConfigureAwait(false);
        if (workPackage is null)
        {
            return Result.Failure<WorkPackageCostCodesResponse>(Error.NotFound(
                CoreErrorCodes.WorkPackageNotFound, "Work package not found."));
        }

        if (workPackage.Status == WorkPackageStatus.Archived)
        {
            return Result.Failure<WorkPackageCostCodesResponse>(Error.Validation(
                CoreErrorCodes.WorkPackageInvalidTransition, "An archived work package is read-only."));
        }

        // BR-COR-21: only active postable codes of the work package's trade, or shared ones.
        var allowed = await db.CostCodes
            .CountAsync(c => ids.Contains(c.Id) && c.IsActive && c.IsPostable
                && (c.TradeId == null || c.TradeId == workPackage.TradeId), ct)
            .ConfigureAwait(false);
        if (allowed != ids.Length)
        {
            return Result.Failure<WorkPackageCostCodesResponse>(Error.Validation(
                CoreErrorCodes.CostCodeNotAllowedForWorkPackage,
                "Every cost code must be active, postable and belong to the work package's trade or to none."));
        }

        var existing = await db.WorkPackageCostCodes.Where(l => l.WorkPackageId == id)
            .ToListAsync(ct).ConfigureAwait(false);
        db.WorkPackageCostCodes.RemoveRange(existing);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        db.WorkPackageCostCodes.AddRange(ids.Select(costCodeId => WorkPackageCostCode.Create(
            Guid.CreateVersion7(), tenantContext.Current, id, costCodeId, costCodeId == request.DefaultCostCodeId)));

        workPackage.UpdatedAt = clock.UtcNow.UtcDateTime;
        workPackage.UpdatedBy = actorId;
        await outbox.PublishAsync(
                new WorkPackageUpdatedV1(
                    WorkPackageId: workPackage.Id,
                    ProjectId: workPackage.ProjectId,
                    ChangedFields: ["costCodes"],
                    Status: workPackage.Status.ToDbValue(),
                    PreviousStatus: null,
                    CostCodeIds: ids, NameAr: workPackage.NameAr),
                projectId: workPackage.ProjectId,
                actorId: actorId,
                cancellationToken: ct)
            .ConfigureAwait(false);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);

        return Result.Success(new WorkPackageCostCodesResponse(id, ids, request.DefaultCostCodeId));
    }

    public async Task<Result<WorkPackagePage>> ListAsync(
        WorkPackageListQuery query, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<WorkPackagePage>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var items = db.WorkPackages.AsNoTracking().AsQueryable();

        if (query.VisibleProjectIds is not null)
        {
            var visible = query.VisibleProjectIds.ToArray();
            items = items.Where(wp => visible.Contains(wp.ProjectId));
        }

        if (query.ProjectId is { } projectId)
        {
            items = items.Where(wp => wp.ProjectId == projectId);
        }

        if (query.TradeId is { } tradeId)
        {
            items = items.Where(wp => wp.TradeId == tradeId);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            WorkPackageStatus status;
            try
            {
                status = WorkPackageEnumExtensions.ParseWorkPackageStatus(query.Status);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<WorkPackagePage>(Error.Validation(
                    "core.work_package_status_invalid", "Unknown work package status."));
            }

            items = items.Where(wp => wp.Status == status);
        }

        if (!KeysetCursor.TryDecode(query.Cursor, out var cursor))
        {
            return Result.Failure<WorkPackagePage>(Error.Validation(
                "core.cursor_invalid", "The cursor is not valid."));
        }

        if (cursor is { } c)
        {
            items = items.Where(wp =>
                wp.CreatedAt < c.CreatedAt || (wp.CreatedAt == c.CreatedAt && wp.Id.CompareTo(c.Id) < 0));
        }

        var limit = Math.Clamp(query.Limit, 1, 200);
        var rows = await items
            .OrderByDescending(wp => wp.CreatedAt)
            .ThenByDescending(wp => wp.Id)
            .Take(limit + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var hasMore = rows.Count > limit;
        var page = rows.Take(limit).ToList();
        var next = hasMore ? KeysetCursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;

        return Result.Success(new WorkPackagePage(page.Select(ToSummary).ToList(), next));
    }

    public async Task<Result<WorkPackageSummary>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateWorkPackageRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                "core.work_package_id_invalid", "Work package or actor ID cannot be empty."));
        }

        if (!string.IsNullOrWhiteSpace(request.DefaultUnitCode) && !await UnitExists(request.DefaultUnitCode, ct).ConfigureAwait(false))
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                CoreErrorCodes.WorkPackageUnitUnknown, "The default unit does not exist or is inactive."));
        }

        ProgressMethod? parsedMethod = null;
        if (request.ProgressMethod is not null)
        {
            try
            {
                parsedMethod = WorkPackageEnumExtensions.ParseProgressMethod(request.ProgressMethod);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<WorkPackageSummary>(Error.Validation(
                    CoreErrorCodes.ProgressMethodInvalid, "Unknown progress method."));
            }
        }

        if (parsedMethod is not null || request.IsTimeRelated is not null)
        {
            var usage = await _usage.CheckAsync(ReferenceEntityTypes.WorkPackage, id, ct).ConfigureAwait(false);
            if (usage.IsFailure)
            {
                return Result.Failure<WorkPackageSummary>(usage.Error);
            }

            if (usage.Value.Any(u => u.UsageCount > 0 || u.OpenCount > 0))
            {
                return Result.Failure<WorkPackageSummary>(Error.Validation(
                    CoreErrorCodes.ProgressMethodLocked,
                    "Progress method and time-related flag are locked once progress or budget is recorded."));
            }
        }

        var changed = new List<string>();
        if (request.NameAr is not null) changed.Add("nameAr");
        if (request.NameEn is not null) changed.Add("nameEn");
        if (request.DefaultUnitCode is not null) changed.Add("defaultUnitCode");
        if (request.ResponsibleUserId is not null) changed.Add("responsibleUserId");
        if (request.SortOrder is not null) changed.Add("sortOrder");
        if (parsedMethod is not null) changed.Add("progressMethod");
        if (request.IsTimeRelated is not null) changed.Add("isTimeRelated");

        return await ExecuteLifecycleAction(
                id, expectedRowVersion,
                wp =>
                {
                    wp.UpdateDetails(request.NameAr, request.NameEn, request.DefaultUnitCode, request.ResponsibleUserId, request.SortOrder);
                    if (parsedMethod is not null || request.IsTimeRelated is not null)
                    {
                        wp.UpdateProgressConfiguration(parsedMethod, request.IsTimeRelated);
                    }
                },
                requireOpenProject: false,
                publish: async (wp, previous, token) => await outbox.PublishAsync(
                    new WorkPackageUpdatedV1(
                        WorkPackageId: wp.Id,
                        ProjectId: wp.ProjectId,
                        ChangedFields: [.. changed],
                        Status: wp.Status.ToDbValue(),
                        PreviousStatus: null,
                        CostCodeIds: await CostCodeIds(wp.Id, token).ConfigureAwait(false), NameAr: wp.NameAr),
                    projectId: wp.ProjectId,
                    actorId: actorId,
                    cancellationToken: token).ConfigureAwait(false),
                actorId: actorId,
                ct: ct)
            .ConfigureAwait(false);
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

    public async Task<Result<WorkPackageSummary>> ActivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Activate(),
                requireOpenProject: true, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> HoldAsync(
        Guid id, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                CoreErrorCodes.WorkPackageReasonRequired, "Hold reason is required."));
        }

        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Hold(reason),
                requireOpenProject: false, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Resume(),
                requireOpenProject: true, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> CompleteAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        var usage = await _usage.CheckAsync(ReferenceEntityTypes.WorkPackage, id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure<WorkPackageSummary>(usage.Error);
        }

        if (usage.Value.Any(u => u.OpenCount > 0))
        {
            return Result.Failure<WorkPackageSummary>(Error.Validation(
                CoreErrorCodes.WorkPackageOpenItems, "The work package still has open requests in other modules."));
        }

        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Complete(),
                requireOpenProject: false, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ReopenAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Reopen(),
                requireOpenProject: true, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> ArchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        var usage = await _usage.CheckAsync(ReferenceEntityTypes.WorkPackage, id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure<WorkPackageSummary>(usage.Error);
        }

        // BR-COR-22: no open items, and either completed or never used.
        var hasOpen = usage.Value.Any(u => u.OpenCount > 0);
        var isUsed = usage.Value.Any(u => u.UsageCount > 0);
        if (hasOpen || (isUsed && !await db.WorkPackages
                .AnyAsync(wp => wp.Id == id && wp.Status == WorkPackageStatus.Completed, ct)
                .ConfigureAwait(false)))
        {
            var counts = string.Join(", ", usage.Value
                .Where(u => u.UsageCount > 0 || u.OpenCount > 0)
                .Select(u => $"{u.Module}:{u.UsageCount}({u.OpenCount} open)"));
            return Result.Failure<WorkPackageSummary>(Error.Conflict(
                CoreErrorCodes.WorkPackageInUse,
                string.IsNullOrEmpty(counts)
                    ? "The work package is in use and cannot be archived."
                    : $"The work package is in use ({counts}) and cannot be archived."));
        }

        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Archive(),
                requireOpenProject: false,
                publish: async (wp, previous, token) =>
                {
                    await PublishStatusUpdated(wp, previous, token).ConfigureAwait(false);
                    await outbox.PublishAsync(
                        new WorkPackageArchivedV1(wp.Id, wp.ProjectId, wp.Code),
                        projectId: wp.ProjectId,
                        cancellationToken: token).ConfigureAwait(false);
                },
                ct: ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<WorkPackageSummary>> UnarchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, expectedRowVersion, wp => wp.Unarchive(),
                requireOpenProject: true, publish: PublishStatusUpdated, ct: ct)
            .ConfigureAwait(false);
    }

    private async Task PublishStatusUpdated(WorkPackage wp, WorkPackageStatus previous, CancellationToken ct) =>
        await outbox.PublishAsync(
            new WorkPackageUpdatedV1(
                WorkPackageId: wp.Id,
                ProjectId: wp.ProjectId,
                ChangedFields: ["status"],
                Status: wp.Status.ToDbValue(),
                PreviousStatus: previous.ToDbValue(),
                CostCodeIds: await CostCodeIds(wp.Id, ct).ConfigureAwait(false), NameAr: wp.NameAr),
            projectId: wp.ProjectId,
            cancellationToken: ct).ConfigureAwait(false);

    private Task<Guid[]> CostCodeIds(Guid workPackageId, CancellationToken ct) =>
        db.WorkPackageCostCodes
            .Where(c => c.WorkPackageId == workPackageId)
            .Select(c => c.CostCodeId)
            .ToArrayAsync(ct);

    // BR-COR-19: <zoneCode>-<tradeCode>. The trade was validated before this is called.
    private async Task<string> AllocateCode(Project project, CreateWorkPackageRequest request, CancellationToken ct)
    {
        var taken = (await db.WorkPackages
                .Where(w => w.ProjectId == project.Id)
                .Select(w => w.Code)
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);

        var tradeCode = await db.Trades
            .Where(t => t.Id == request.TradeId)
            .Select(t => t.Code)
            .SingleAsync(ct)
            .ConfigureAwait(false);

        var zoneCode = request.ZoneId is { } zoneId
            ? await db.Zones.Where(z => z.Id == zoneId).Select(z => z.Code).SingleOrDefaultAsync(ct)
                .ConfigureAwait(false)
            : null;

        return WorkPackageCodes.Next(tradeCode, zoneCode, taken);
    }

    private async Task<Result<WorkPackageSummary>> ExecuteLifecycleAction(
        Guid workPackageId,
        uint? expectedRowVersion,
        Action<WorkPackage> action,
        bool requireOpenProject,
        Func<WorkPackage, WorkPackageStatus, CancellationToken, Task> publish,
        Guid? actorId = null,
        CancellationToken ct = default)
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

        if (expectedRowVersion.HasValue && workPackage.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({workPackage.RowVersion}) does not match the supplied If-Match precondition."));
        }

        if (requireOpenProject)
        {
            // Bringing a work package back to life is refused once the project is closed or cancelled (BR-COR-19).
            var projectStatus = await db.Projects
                .Where(p => p.Id == workPackage.ProjectId)
                .Select(p => (ProjectStatus?)p.Status)
                .SingleOrDefaultAsync(ct)
                .ConfigureAwait(false);

            if (projectStatus is ProjectStatus.Closed or ProjectStatus.Cancelled)
            {
                return Result.Failure<WorkPackageSummary>(Error.Validation(
                    CoreErrorCodes.ProjectClosed, "The project is closed or cancelled."));
            }
        }

        try
        {
            var previous = workPackage.Status;
            action(workPackage);
            workPackage.UpdatedAt = clock.UtcNow.UtcDateTime;
            if (actorId.HasValue)
            {
                workPackage.UpdatedBy = actorId.Value;
            }

            await publish(workPackage, previous, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(workPackage));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<WorkPackageSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Unarchive: another work package took the (trade, zone) slot in the meantime.
            return Result.Failure<WorkPackageSummary>(DuplicateError());
        }
    }

    /// <summary>
    /// The zone must belong to the project and be active, the parent must be a live work package of the
    /// same project, and the default unit must exist (BR-COR-19 / COR-104 IZoneDirectory contract).
    /// </summary>
    private async Task<Error?> ValidateReferences(CreateWorkPackageRequest request, CancellationToken ct)
    {
        if (request.ZoneId is { } zoneId)
        {
            var zoneOk = await db.Zones.AnyAsync(
                    z => z.Id == zoneId && z.ProjectId == request.ProjectId && z.Status == ZoneStatus.Active, ct)
                .ConfigureAwait(false);
            if (!zoneOk)
            {
                return Error.Validation(
                    CoreErrorCodes.WorkPackageZoneInvalid, "The zone does not exist in this project or is archived.");
            }
        }

        var tradeEnabled = await db.Trades
            .Where(t => t.Id == request.TradeId)
            .Select(t => (bool?)t.IsEnabled)
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (tradeEnabled is null)
        {
            return Error.Validation(CoreErrorCodes.TradeNotFound, "The trade does not exist.");
        }

        if (tradeEnabled is false)
        {
            return Error.Validation(CoreErrorCodes.TradeDisabled, "The trade is disabled.");
        }

        if (request.ParentId is { } parentId)
        {
            var parent = await db.WorkPackages
                .Where(wp => wp.Id == parentId && wp.ProjectId == request.ProjectId && wp.Status != WorkPackageStatus.Archived)
                .Select(wp => new { wp.ParentId })
                .SingleOrDefaultAsync(ct)
                .ConfigureAwait(false);
            if (parent is null || parent.ParentId is not null)
            {
                return Error.Validation(
                    CoreErrorCodes.WorkPackageParentInvalid,
                    "The parent work package does not exist in this project, is archived, or is already a sub-package.");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.DefaultUnitCode)
            && !await UnitExists(request.DefaultUnitCode, ct).ConfigureAwait(false))
        {
            return Error.Validation(
                CoreErrorCodes.WorkPackageUnitUnknown, "The default unit does not exist or is inactive.");
        }

        return null;
    }

    private Task<bool> UnitExists(string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return db.Units.AnyAsync(u => u.Code == normalized && u.IsActive, ct);
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private static Error DuplicateError() => Error.Conflict(
        CoreErrorCodes.WorkPackageDuplicate,
        "A work package with the same code, or the same trade and zone, already exists in this project.");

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
        Status: workPackage.Status.ToDbValue(),
        ProgressMethod: workPackage.ProgressMethod.ToDbValue(),
        IsTimeRelated: workPackage.IsTimeRelated,
        RowVersion: workPackage.RowVersion);
}
