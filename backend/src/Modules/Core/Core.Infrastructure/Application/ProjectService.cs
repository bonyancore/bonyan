using System.Globalization;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Adapters;
using Construction.Core.Infrastructure.Jobs;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Readiness;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Application;

internal sealed class ProjectService(
    CoreDbContext db,
    IOutbox outbox,
    ICorePlatformGateway platform,
    IClock clock,
    ITenantContext tenantContext,
    IPartyDirectory? partyDirectory = null,
    ProjectReadinessEvaluator? readinessEvaluator = null,
    ReferenceUsageChecker? usageChecker = null,
    IServiceScopeFactory? scopeFactory = null) : IProjectService
{
    private const int MaxPageSize = 200;

    private readonly IPartyDirectory _parties = partyDirectory ?? new PartyDirectoryAdapter(db);
    private readonly ProjectReadinessEvaluator _readiness =
        readinessEvaluator ?? new ProjectReadinessEvaluator([new CoreReadinessProvider(db)]);
    private readonly ReferenceUsageChecker _usage = usageChecker ?? ReferenceUsageChecker.None;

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

        ProjectType projectType;
        try
        {
            projectType = ProjectEnumExtensions.ParseProjectType(request.ProjectType);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(
                CoreErrorCodes.ProjectTypeInvalid, "Unknown project type."));
        }

        var partyCheck = await ValidateParty(request.ClientPartyId, "client", ct).ConfigureAwait(false);
        if (partyCheck is not null)
        {
            return Result.Failure<ProjectSummary>(partyCheck);
        }

        if (!string.IsNullOrWhiteSpace(request.ContractCurrency))
        {
            var hasCurrencies = await db.Currencies.AsNoTracking().AnyAsync(ct).ConfigureAwait(false);
            if (hasCurrencies)
            {
                var normCurrency = request.ContractCurrency.Trim().ToUpperInvariant();
                var currencyRow = await db.Currencies
                    .AsNoTracking()
                    .Where(c => c.Code == normCurrency)
                    .Select(c => (bool?)c.IsEnabled)
                    .FirstOrDefaultAsync(ct)
                    .ConfigureAwait(false);

                if (currencyRow is null)
                {
                    return Result.Failure<ProjectSummary>(Error.Validation(
                        CoreErrorCodes.CurrencyUnknown, $"Currency '{normCurrency}' is not configured."));
                }

                if (!currencyRow.Value)
                {
                    return Result.Failure<ProjectSummary>(Error.Validation(
                        CoreErrorCodes.CurrencyNotEnabled, $"Currency '{normCurrency}' is not enabled."));
                }
            }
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
            db.ProjectSetupSteps.AddRange(SetupSteps.All.Select(step =>
                ProjectSetupStep.Create(Guid.CreateVersion7(), tenantId, project.Id, step)));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            // Commit transaction
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            // Spec 02: creator becomes project member `project_manager`
            await platform.EnsureProjectCreatorMemberAsync(tenantId.Value, project.Id, actorId, ct)
                .ConfigureAwait(false);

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
    }

    public async Task<Result<ProjectSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var project = await LoadForRead(id, ct).ConfigureAwait(false);
        return project.IsFailure
            ? Result.Failure<ProjectSummary>(project.Error)
            : Result.Success(ToSummary(project.Value));
    }

    public async Task<Result<ProjectDetail>> GetDetailAsync(
        Guid id, bool includeContractValue, CancellationToken ct = default)
    {
        var project = await LoadForRead(id, ct).ConfigureAwait(false);
        return project.IsFailure
            ? Result.Failure<ProjectDetail>(project.Error)
            : Result.Success(ToDetail(project.Value, includeContractValue));
    }

    public async Task<Result<ProjectPage>> ListAsync(
        ProjectListQuery query, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectPage>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var projects = db.Projects.AsNoTracking().AsQueryable();

        if (query.VisibleProjectIds is not null)
        {
            var visible = query.VisibleProjectIds.ToArray();
            projects = projects.Where(p => visible.Contains(p.Id));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            ProjectStatus status;
            try
            {
                status = ProjectEnumExtensions.ParseProjectStatus(query.Status);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<ProjectPage>(Error.Validation(
                    "core.project_status_invalid", "Unknown project status."));
            }

            projects = projects.Where(p => p.Status == status);
        }
        else
        {
            // Spec 02 §5.1: cancelled projects are hidden from default lists.
            projects = projects.Where(p => p.Status != ProjectStatus.Cancelled);
        }

        if (!string.IsNullOrWhiteSpace(query.ProjectType))
        {
            ProjectType type;
            try
            {
                type = ProjectEnumExtensions.ParseProjectType(query.ProjectType);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<ProjectPage>(Error.Validation(
                    CoreErrorCodes.ProjectTypeInvalid, "Unknown project type."));
            }

            projects = projects.Where(p => p.ProjectType == type);
        }

        if (query.ClientPartyId is { } clientId)
        {
            projects = projects.Where(p => p.ClientPartyId == clientId);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var pattern = "%" + query.Q.Trim()
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", @"\%", StringComparison.Ordinal)
                .Replace("_", @"\_", StringComparison.Ordinal) + "%";
            projects = projects.Where(p =>
                EF.Functions.ILike(p.Code, pattern) ||
                EF.Functions.ILike(p.NameAr, pattern) ||
                (p.NameEn != null && EF.Functions.ILike(p.NameEn, pattern)));
        }

        if (!KeysetCursor.TryDecode(query.Cursor, out var cursor))
        {
            return Result.Failure<ProjectPage>(Error.Validation(
                "core.cursor_invalid", "The cursor is not valid."));
        }

        if (cursor is { } c)
        {
            // (created_at, id) descending, the order of ix_projects_created_at_id.
            projects = projects.Where(p =>
                p.CreatedAt < c.CreatedAt || (p.CreatedAt == c.CreatedAt && p.Id.CompareTo(c.Id) < 0));
        }

        var limit = Math.Clamp(query.Limit, 1, MaxPageSize);
        var rows = await projects
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Take(limit + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var hasMore = rows.Count > limit;
        var page = rows.Take(limit).ToList();
        var next = hasMore ? KeysetCursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;

        return Result.Success(new ProjectPage(page.Select(ToSummary).ToList(), next));
    }

    public async Task<Result<ProjectDetail>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateProjectRequest request,
        uint? expectedRowVersion = null,
        bool includeContractValue = true,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<ProjectDetail>(Error.Validation(
                "core.project_identity_invalid", "Project or actor ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ProjectDetail>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        ContractType? contractType = null;
        if (!string.IsNullOrWhiteSpace(request.ContractType))
        {
            try
            {
                contractType = ProjectEnumExtensions.ParseContractType(request.ContractType);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<ProjectDetail>(Error.Validation(
                    CoreErrorCodes.ProjectContractTypeInvalid, "Unknown contract type."));
            }
        }

        var clientCheck = await ValidateParty(request.ClientPartyId, "client", ct).ConfigureAwait(false);
        if (clientCheck is not null)
        {
            return Result.Failure<ProjectDetail>(clientCheck);
        }

        var consultantCheck = await ValidateParty(request.ConsultantPartyId, "consultant", ct).ConfigureAwait(false);
        if (consultantCheck is not null)
        {
            return Result.Failure<ProjectDetail>(consultantCheck);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct).ConfigureAwait(false);
        if (project is null)
        {
            return Result.Failure<ProjectDetail>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        if (expectedRowVersion.HasValue && project.RowVersion != expectedRowVersion.Value)
        {
            return Result.Failure<ProjectDetail>(PreconditionFailed(project.RowVersion));
        }

        try
        {
            project.UpdateDetails(new ProjectDetailsUpdate
            {
                NameAr = request.NameAr,
                NameEn = request.NameEn,
                ClientPartyId = request.ClientPartyId,
                ConsultantPartyId = request.ConsultantPartyId,
                ContractType = contractType,
                ContractValueAmount = request.ContractValueAmount,
                ContractValueIncludesVat = request.ContractValueIncludesVat,
                VatTaxCodeId = request.VatTaxCodeId,
                Address = request.Address,
                City = request.City,
                Governorate = request.Governorate,
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                PlannedStartDate = request.PlannedStartDate,
                PlannedEndDate = request.PlannedEndDate,
                GrossFloorAreaM2 = request.GrossFloorAreaM2,
                SiteTimezone = request.SiteTimezone,
                SiteRolesSeeCosts = request.SiteRolesSeeCosts,
            });
            project.UpdatedAt = clock.UtcNow.UtcDateTime;
            project.UpdatedBy = actorId;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToDetail(project, includeContractValue));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ProjectDetail>(ConcurrentModification());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectDetail>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<ProjectSummary>> StartSetupAsync(
        Guid id,
        Guid actorId,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, actorId, expectedRowVersion,
                p => p.StartSetup(),
                (p, from, token) => PublishStatusChanged(p, from, null, actorId, token),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> ActivateAsync(
        Guid id,
        Guid actorId,
        ActivateProjectRequest request,
        uint? expectedRowVersion = null,
        bool mayOverrideBlockers = false,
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
            return Result.Failure<ProjectSummary>(PreconditionFailed(project.RowVersion));
        }

        try
        {
            // The domain guards (status, client, planned dates) come first and can never be overridden.
            project.Activate(request.ActualStartDate, clock.UtcNow);

            // BR-COR-15/16: evaluate again now, never trust the cache.
            var evaluation = await _readiness.EvaluateAsync(project.Id, ct).ConfigureAwait(false);
            var blockerKeys = evaluation.Blockers.Select(b => b.Check.CheckKey).ToList();
            if (blockerKeys.Count > 0)
            {
                var refusal = CheckOverride(request, mayOverrideBlockers, blockerKeys);
                if (refusal is not null)
                {
                    return Result.Failure<ProjectSummary>(refusal);
                }

                project.RecordGoLiveOverride(request.Reason!, actorId);
            }

            await ReadinessCache.StageAsync(db, tenantContext.Current, project.Id, evaluation, clock.UtcNow, ct)
                .ConfigureAwait(false);
            await ReadinessCache.CompleteStepsAsync(
                    db, tenantContext.Current, project.Id, evaluation, actorId, clock.UtcNow, ct)
                .ConfigureAwait(false);
            project.UpdatedAt = clock.UtcNow.UtcDateTime;
            project.UpdatedBy = actorId;

            await ActivatePlannedWorkPackages(project.Id, actorId, ct).ConfigureAwait(false);

            await outbox.PublishAsync(
                new ProjectActivatedV1(
                    ProjectId: project.Id,
                    ActualStartDate: request.ActualStartDate,
                    GoLiveOverridden: blockerKeys.Count > 0,
                    OverriddenCheckKeys: [.. blockerKeys],
                    TradeTemplateId: project.TradeTemplateId),
                projectId: project.Id,
                actorId: actorId,
                cancellationToken: ct)
                .ConfigureAwait(false);

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            await NotifyProjectAsync(
                project, CorePermissions.ProjectView, "COR_PROJECT_ACTIVATED",
                $"activated:{project.Id:N}",
                new Dictionary<string, object?> { ["project"] = project.NameAr },
                ct).ConfigureAwait(false);

            if (blockerKeys.Count > 0)
            {
                await NotifyProjectAsync(
                    project, CorePermissions.ProjectActivateOverride, "COR_PROJECT_OVERRIDE",
                    $"override:{project.Id:N}",
                    new Dictionary<string, object?>
                    {
                        ["project"] = project.NameAr,
                        ["checks"] = string.Join(", ", blockerKeys)
                    },
                    ct).ConfigureAwait(false);
            }

            return Result.Success(ToSummary(project));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ProjectSummary>(ConcurrentModification());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<ProjectSummary>> HoldAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        var result = await ExecuteLifecycleAction(
                id, actorId, expectedRowVersion,
                p => p.Hold(reason),
                (p, from, token) => PublishStatusChanged(p, from, p.HoldReason, actorId, token),
                ct)
            .ConfigureAwait(false);

        if (result.IsSuccess)
        {
            await NotifyProjectIdAsync(
                result.Value.Id, result.Value.NameAr, CorePermissions.ProjectView, "COR_PROJECT_ON_HOLD",
                $"hold:{result.Value.Id:N}:{clock.UtcNow.UtcTicks}",
                new Dictionary<string, object?>
                {
                    ["project"] = result.Value.NameAr,
                    ["reason"] = reason
                },
                ct).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<Result<ProjectSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        var result = await ExecuteLifecycleAction(
                id, null, expectedRowVersion,
                p => p.Resume(),
                (p, from, token) => PublishStatusChanged(p, from, null, null, token),
                ct)
            .ConfigureAwait(false);

        if (result.IsSuccess)
        {
            await NotifyProjectIdAsync(
                result.Value.Id, result.Value.NameAr, CorePermissions.ProjectView, "COR_PROJECT_RESUMED",
                $"resume:{result.Value.Id:N}:{clock.UtcNow.UtcTicks}",
                new Dictionary<string, object?> { ["project"] = result.Value.NameAr },
                ct).ConfigureAwait(false);
        }

        return result;
    }

    private Task NotifyProjectAsync(
        Project project,
        string permissionCode,
        string templateCode,
        string discriminator,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken ct) =>
        NotifyProjectIdAsync(project.Id, project.NameAr, permissionCode, templateCode, discriminator, parameters, ct);

    private async Task NotifyProjectIdAsync(
        Guid projectId,
        string projectName,
        string permissionCode,
        string templateCode,
        string discriminator,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken ct)
    {
        if (scopeFactory is null || !tenantContext.HasTenant)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<ProjectService>>();
        await CoreJobSupport.NotifyPermissionHoldersAsync(
            scopeFactory,
            scope.ServiceProvider,
            tenantContext.Current,
            permissionCode,
            templateCode,
            discriminator,
            $"/projects/{projectId}",
            "project",
            projectId,
            parameters,
            logger,
            ct,
            projectId: projectId).ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> BeginClosingAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, null, expectedRowVersion,
                p => p.BeginClosing(),
                (p, from, token) => PublishStatusChanged(p, from, null, null, token),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> CloseAsync(
        Guid id, Guid actorId, DateOnly actualEndDate, string? reason,
        uint? expectedRowVersion = null,
        bool overrideBlockers = false,
        CancellationToken ct = default)
    {
        // BR-COR-17: open items in other modules block closing unless overridden with a written reason.
        var usage = await _usage.CheckAsync(ReferenceEntityTypes.Project, id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure<ProjectSummary>(usage.Error);
        }

        var blockers = usage.Value.Where(u => u.OpenCount > 0).ToList();
        if (blockers.Count > 0 && (!overrideBlockers || (reason?.Trim().Length ?? 0) < 10))
        {
            var detail = string.Join(", ", blockers.Select(u => $"{u.Module}: {u.OpenCount}"));
            return Result.Failure<ProjectSummary>(Error.Validation(
                CoreErrorCodes.ProjectCloseBlocked,
                $"The project has open items ({detail}). Resolve them or override with a reason of at least 10 characters."));
        }

        return await ExecuteLifecycleAction(
                id, actorId, expectedRowVersion,
                p => p.Close(actualEndDate, clock.UtcNow, reason),
                async (p, _, token) => await outbox.PublishAsync(
                        new ProjectClosedV1(
                            ProjectId: p.Id,
                            ActualEndDate: actualEndDate,
                            ClosedAt: p.ClosedAt ?? clock.UtcNow,
                            Overridden: blockers.Count > 0),
                        projectId: p.Id,
                        actorId: actorId,
                        cancellationToken: token)
                    .ConfigureAwait(false),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> ReopenAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        return await ExecuteLifecycleAction(
                id, actorId, expectedRowVersion,
                p => p.Reopen(reason),
                (p, from, token) => PublishStatusChanged(p, from, reason.Trim(), actorId, token),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ProjectSummary>> CancelAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        var usage = await _usage.CheckAsync(ReferenceEntityTypes.Project, id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure<ProjectSummary>(usage.Error);
        }

        if (usage.Value.Any(u => u.UsageCount > 0 || u.OpenCount > 0))
        {
            return Result.Failure<ProjectSummary>(Error.Conflict(
                CoreErrorCodes.ProjectInUse, "The project is already used by other modules and cannot be cancelled."));
        }

        return await ExecuteLifecycleAction(
                id, null, expectedRowVersion,
                p => p.Cancel(),
                (p, from, token) => PublishStatusChanged(p, from, null, null, token),
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>Spec 02 §5.1: activating a project activates its planned work packages.</summary>
    private async Task ActivatePlannedWorkPackages(Guid projectId, Guid actorId, CancellationToken ct)
    {
        var planned = await db.WorkPackages
            .Where(w => w.ProjectId == projectId && w.Status == WorkPackageStatus.Planned)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var workPackage in planned)
        {
            workPackage.Activate();
            workPackage.UpdatedAt = clock.UtcNow.UtcDateTime;
            workPackage.UpdatedBy = actorId;

            await outbox.PublishAsync(
                    new WorkPackageUpdatedV1(
                        WorkPackageId: workPackage.Id,
                        ProjectId: projectId,
                        ChangedFields: ["status"],
                        Status: workPackage.Status.ToDbValue(),
                        PreviousStatus: WorkPackageStatus.Planned.ToDbValue(), NameAr: workPackage.NameAr),
                    projectId: projectId,
                    actorId: actorId,
                    cancellationToken: ct)
                .ConfigureAwait(false);
        }
    }

    private Task PublishStatusChanged(
        Project project, ProjectStatus from, string? reason, Guid? actorId, CancellationToken ct) =>
        outbox.PublishAsync(
            new ProjectStatusChangedV1(
                ProjectId: project.Id,
                From: from.ToDbValue(),
                To: project.Status.ToDbValue(),
                Reason: reason,
                ChangedAt: clock.UtcNow),
            projectId: project.Id,
            actorId: actorId,
            cancellationToken: ct);

    private async Task<Result<ProjectSummary>> ExecuteLifecycleAction(
        Guid projectId,
        Guid? actorId,
        uint? expectedRowVersion,
        Action<Project> action,
        Func<Project, ProjectStatus, CancellationToken, Task> publish,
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
            return Result.Failure<ProjectSummary>(PreconditionFailed(project.RowVersion));
        }

        try
        {
            var from = project.Status;
            action(project);

            if (actorId.HasValue)
            {
                project.UpdatedAt = clock.UtcNow.UtcDateTime;
                project.UpdatedBy = actorId.Value;
            }

            await publish(project, from, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(project));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ProjectSummary>(ConcurrentModification());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    private async Task<Result<Project>> LoadForRead(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<Project>(Error.Validation(
                "core.project_id_invalid", "Project ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<Project>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var project = await db.Projects
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id, ct)
            .ConfigureAwait(false);

        return project is null
            ? Result.Failure<Project>(Error.NotFound(CoreErrorCodes.ProjectNotFound, "Project not found."))
            : Result.Success(project);
    }

    private async Task<Error?> ValidateParty(Guid? partyId, string? requiredRole, CancellationToken ct)
    {
        if (partyId is null)
        {
            return null;
        }

        var party = await _parties.ValidateActiveAsync(partyId.Value, requiredRole: requiredRole, ct)
            .ConfigureAwait(false);
        return party.IsFailure ? party.Error : null;
    }

    private static Error? CheckOverride(
        ActivateProjectRequest request, bool mayOverride, List<string> blockerKeys)
    {
        if (!request.Override)
        {
            return Error.Validation(CoreErrorCodes.ReadinessBlockersOpen,
                "The project is not ready to activate: " + string.Join(", ", blockerKeys));
        }

        if (!mayOverride)
        {
            return Error.Forbidden(CoreErrorCodes.ProjectOverrideNotAllowed,
                "Overriding readiness blockers requires core.project.activate_override.");
        }

        return (request.Reason?.Trim().Length ?? 0) < 10
            ? Error.Validation(CoreErrorCodes.ActivationOverrideReasonRequired,
                "An override reason of at least 10 characters is required.")
            : null;
    }

    private static Error PreconditionFailed(uint currentVersion) => Error.PreconditionFailed(
        "concurrency.precondition_failed",
        $"The resource current version ({currentVersion}) does not match the supplied If-Match precondition.");

    private static Error ConcurrentModification() => Error.PreconditionFailed(
        "concurrency.precondition_failed",
        "The resource was modified concurrently. Refresh and retry with the latest ETag.");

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

    private static ProjectDetail ToDetail(Project project, bool includeContractValue) => new(
        Id: project.Id,
        Code: project.Code,
        NameAr: project.NameAr,
        NameEn: project.NameEn,
        Status: project.Status.ToDbValue(),
        ProjectType: project.ProjectType.ToDbValue(),
        ContractCurrency: project.ContractCurrency,
        ClientPartyId: project.ClientPartyId,
        ConsultantPartyId: project.ConsultantPartyId,
        ContractType: project.ContractType?.ToDbValue(),
        ContractValueAmount: (includeContractValue || project.SiteRolesSeeCosts) ? project.ContractValueAmount : null,
        ContractValueIncludesVat: project.ContractValueIncludesVat,
        Address: project.Address,
        City: project.City,
        Governorate: project.Governorate,
        PlannedStartDate: project.PlannedStartDate,
        PlannedEndDate: project.PlannedEndDate,
        ActualStartDate: project.ActualStartDate,
        ActualEndDate: project.ActualEndDate,
        GrossFloorAreaM2: project.GrossFloorAreaM2,
        SiteTimezone: project.SiteTimezone,
        CountryCode: project.CountryCode,
        OriginType: project.OriginType.ToDbValue(),
        CurrentSetupStep: project.CurrentSetupStep,
        TradeTemplateId: project.TradeTemplateId,
        SiteRolesSeeCosts: project.SiteRolesSeeCosts,
        RowVersion: project.RowVersion);
}

/// <summary>Opaque keyset cursor over (created_at, id), shared by the Core list endpoints.</summary>
internal static class KeysetCursor
{
    public static string Encode(DateTime createdAt, Guid id) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{createdAt.Ticks}|{id:N}")));

    /// <summary>A missing cursor decodes to null and succeeds; a malformed one fails.</summary>
    public static bool TryDecode(string? cursor, out (DateTime CreatedAt, Guid Id)? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return true;
        }

        try
        {
            var text = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = text.Split('|');
            if (parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && Guid.TryParseExact(parts[1], "N", out var id))
            {
                value = (new DateTime(ticks, DateTimeKind.Utc), id);
                return true;
            }
        }
        catch (FormatException)
        {
            // falls through to false
        }
        catch (ArgumentOutOfRangeException)
        {
            // falls through to false
        }

        return false;
    }
}
