using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Application.Settings;
using Construction.Planning.Core.Application.SiteRequests;
using Construction.Planning.Core.Domain.SiteRequests;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Planning.Infrastructure.SiteRequests;

public sealed class SiteRequestService(PlanningDbContext db, ITenantContext tenant, IProjectContext projects,
    IPlanningNumberGateway numbers, IWorkPackageDirectory workPackages, IZoneDirectory zones,
    ICostCodeDirectory costCodes, IClock clock, IPlanningSettingsService settings,
    IBudgetStatusQuery budgetStatus,
    ISiteRequestPurchaseRequestQuery purchaseRequestLinks) : ISiteRequestService
{
    public async Task<Result<SiteRequestDto>> CreateAsync(Guid actor, CreateSiteRequestInput input, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(input.ProjectId, true, PlanningPermissions.SiteRequestCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (!tenant.HasTenant || input.Lines is null || input.Lines.Count == 0 || input.Lines.Count > 100)
            return Result.Failure<SiteRequestDto>(Invalid("planning.site_request_invalid"));
        var wp = await workPackages.FindAsync(input.ProjectId, input.WorkPackageId, ct).ConfigureAwait(false);
        if (wp is null || wp.Status is not ("active" or "planned"))
            return Result.Failure<SiteRequestDto>(Invalid("planning.activity_reference_invalid"));
        if (input.ZoneId is Guid zone && !await zones.IsActiveAsync(input.ProjectId, zone, ct).ConfigureAwait(false))
            return Result.Failure<SiteRequestDto>(Invalid("planning.activity_reference_invalid"));
        if (input.ActivityId is Guid activity && !await db.Activities.AnyAsync(x => x.Id == activity &&
                x.ProjectId == input.ProjectId && x.WorkPackageId == input.WorkPackageId && !x.IsDeleted, ct).ConfigureAwait(false))
            return Result.Failure<SiteRequestDto>(Invalid("planning.activity_reference_invalid"));
        foreach (var code in input.Lines.Select(x => x.CostCodeId).Distinct())
        {
            var valid = await costCodes.ValidatePostableAsync(code, ct).ConfigureAwait(false);
            if (valid.IsFailure) return Result.Failure<SiteRequestDto>(valid.Error);
        }
        var effective = await settings.GetEffectiveAsync(input.ProjectId, ct).ConfigureAwait(false);
        var zoneInfo = ResolveTimeZone(effective.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, zoneInfo).DateTime);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_SR", id, ct).ConfigureAwait(false);
            var lines = input.Lines.Select(x => SiteRequestLine.Create(Guid.CreateVersion7(), x.CostCodeId,
                x.MaterialId, x.ItemDescription, x.Quantity, x.UnitCode, x.NeededByDate, x.EstimatedUnitPrice)).ToArray();
            var request = SiteRequest.Create(id, tenant.Current, input.ProjectId, input.WorkPackageId,
                input.ActivityId, input.ZoneId, input.ClientRequestId, actor, input.NeededByDate, today,
                input.RequestType, input.Priority, input.Currency, number, lines, input.Notes);
            db.SiteRequests.Add(request);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(await ToDtoAsync(request, ct: ct).ConfigureAwait(false));
        }
        catch (DomainRuleViolation ex) { await tx.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SiteRequestDto>(Invalid(ex.Code)); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SiteRequestDto>(Error.Conflict("planning.site_request_duplicate", "The client request was already recorded."));
        }
    }

    public async Task<Result<SiteRequestDto>> GetAsync(Guid actor, Guid id, CancellationToken ct = default)
    {
        var request = await LoadAsync(id, ct).ConfigureAwait(false);
        if (request is null) return Result.Failure<SiteRequestDto>(NotFound());
        var access = await projects.EnsureAccessAsync(request.ProjectId, false, PlanningPermissions.SiteRequestView, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (request.RequestedBy != actor)
        {
            var supervisor = await projects.EnsureAccessAsync(request.ProjectId, false, PlanningPermissions.SiteRequestViewAll, ct).ConfigureAwait(false);
            if (supervisor.IsFailure) return Result.Failure<SiteRequestDto>(Error.Forbidden("platform.forbidden", "The request is not visible to this user."));
        }
        return Result.Success(await ToDtoAsync(request, ct: ct).ConfigureAwait(false));
    }

    public async Task<Result<IReadOnlyList<SiteRequestDto>>> ListAsync(Guid actor, Guid projectId, bool queue, CancellationToken ct = default)
    {
        var permission = queue ? PlanningPermissions.SiteRequestConfirm : PlanningPermissions.SiteRequestView;
        var access = await projects.EnsureAccessAsync(projectId, false, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<IReadOnlyList<SiteRequestDto>>(access.Error);
        var viewAll = await projects.EnsureAccessAsync(projectId, false, PlanningPermissions.SiteRequestViewAll, ct).ConfigureAwait(false);
        var query = db.SiteRequests.AsNoTracking().Include(x => x.Lines).Where(x => x.ProjectId == projectId);
        if (queue) query = query.Where(x => x.Status == "submitted");
        else if (viewAll.IsFailure) query = query.Where(x => x.RequestedBy == actor);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(100).ToListAsync(ct).ConfigureAwait(false);
        var purchaseRequestIds = await purchaseRequestLinks.GetPurchaseRequestIdsAsync(rows.Select(row => row.Id).ToArray(), ct).ConfigureAwait(false);
        var results = new List<SiteRequestDto>(rows.Count);
        foreach (var row in rows) results.Add(await ToDtoAsync(row, purchaseRequestIds.TryGetValue(row.Id, out var prId) ? prId : null, ct).ConfigureAwait(false));
        return Result.Success<IReadOnlyList<SiteRequestDto>>(results);
    }

    public Task<Result<SiteRequestDto>> SubmitAsync(Guid actor, Guid id, uint? version, CancellationToken ct = default) =>
        ChangeAsync(actor, id, version, PlanningPermissions.SiteRequestCreate, request => request.Submit(actor), ct);

    public async Task<Result<SiteRequestDto>> ConfirmAsync(Guid actor, Guid id, uint? version,
        ConfirmSiteRequestInput input, CancellationToken ct = default)
    {
        var request = await LoadAsync(id, ct).ConfigureAwait(false);
        if (request is null) return Result.Failure<SiteRequestDto>(NotFound());
        var access = await projects.EnsureAccessAsync(request.ProjectId, true, PlanningPermissions.SiteRequestConfirm, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (version is not null && version != request.RowVersion)
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        var wp = await workPackages.FindAsync(request.ProjectId, request.WorkPackageId, ct).ConfigureAwait(false);
        if (wp is null || wp.Status is not ("planned" or "active"))
            return Result.Failure<SiteRequestDto>(Invalid("planning.activity_reference_invalid"));
        try
        {
            request.Confirm(actor, input.Lines?.Select(x => new SiteRequestLineDecision(x.LineId, x.Quantity, x.NeededByDate)).ToArray());
            var requestedAmount = request.Lines.Where(line => line.Quantity > 0m)
                .Sum(line => line.Quantity * line.EstimatedUnitPrice);
            var snapshot = await budgetStatus.GetAsync(request.ProjectId, request.WorkPackageId,
                requestedAmount, request.Currency, ct).ConfigureAwait(false);
            if (snapshot.Status == "over" && !input.OverBudgetAcknowledged)
            {
                db.ChangeTracker.Clear();
                return Result.Failure<SiteRequestDto>(Invalid("planning.site_request_over_budget_ack_required"));
            }
            new EfOutboxWriter(db, tenant, clock).Publish(
                SiteRequestEventMapper.ToConfirmedEvent(request, snapshot.Status, input.OverBudgetAcknowledged),
                request.ProjectId, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(await ToDtoAsync(request, ct: ct).ConfigureAwait(false));
        }
        catch (DomainRuleViolation ex) { db.ChangeTracker.Clear(); return Result.Failure<SiteRequestDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        }
    }

    public Task<Result<SiteRequestDto>> DecideAsync(Guid actor, Guid id, uint? version,
        string action, string reason, CancellationToken ct = default)
    {
        if (action == "cancel")
        {
            return CancelAsync(actor, id, version, reason, ct);
        }

        var permission = PlanningPermissions.SiteRequestConfirm;
        return ChangeAsync(actor, id, version, permission,
            request =>
            {
                if (action == "return") request.Decide(actor, true, reason);
                else if (action == "reject") request.Decide(actor, false, reason);
                else throw new DomainRuleViolation("planning.site_request_invalid");
            },
            ct);
    }

    private async Task<Result<SiteRequestDto>> CancelAsync(Guid actor, Guid id, uint? version, string reason, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct).ConfigureAwait(false);
        if (request is null) return Result.Failure<SiteRequestDto>(NotFound());
        var access = await projects.EnsureAccessAsync(request.ProjectId, true, PlanningPermissions.SiteRequestCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (version is not null && version != request.RowVersion)
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        try
        {
            request.Cancel(actor, reason);
            new EfOutboxWriter(db, tenant, clock).Publish(
                new SiteRequestCancelledV1(request.Id, request.RequestNo, request.ProjectId),
                request.ProjectId, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(await ToDtoAsync(request, ct: ct).ConfigureAwait(false));
        }
        catch (DomainRuleViolation ex) { db.ChangeTracker.Clear(); return Result.Failure<SiteRequestDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        }
    }

    public async Task<Result<SiteRequestDto>> CompleteAsync(Guid actor, Guid id, uint? version, CancellationToken ct = default)
    {
        var request = await LoadAsync(id, ct).ConfigureAwait(false);
        if (request is null) return Result.Failure<SiteRequestDto>(NotFound());
        var access = await projects.EnsureAccessAsync(request.ProjectId, true, PlanningPermissions.SiteRequestConfirm, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (version is not null && version != request.RowVersion)
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        try
        {
            request.Complete(actor);
            var purchaseRequestId = await purchaseRequestLinks.GetPurchaseRequestIdAsync(request.Id, ct).ConfigureAwait(false);
            new EfOutboxWriter(db, tenant, clock).Publish(
                new SiteRequestCompletedV1(request.Id, request.RequestNo, request.ProjectId, purchaseRequestId),
                request.ProjectId, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(await ToDtoAsync(request, purchaseRequestId, ct).ConfigureAwait(false));
        }
        catch (DomainRuleViolation ex) { db.ChangeTracker.Clear(); return Result.Failure<SiteRequestDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        }
    }

    private async Task<Result<SiteRequestDto>> ChangeAsync(Guid actor, Guid id, uint? version, string permission,
        Action<SiteRequest> change, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct).ConfigureAwait(false);
        if (request is null) return Result.Failure<SiteRequestDto>(NotFound());
        var access = await projects.EnsureAccessAsync(request.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<SiteRequestDto>(access.Error);
        if (version is not null && version != request.RowVersion)
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        try
        {
            change(request);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(await ToDtoAsync(request, ct: ct).ConfigureAwait(false));
        }
        catch (DomainRuleViolation ex) { db.ChangeTracker.Clear(); return Result.Failure<SiteRequestDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<SiteRequestDto>(Error.PreconditionFailed("concurrency.precondition_failed", "The site request has changed."));
        }
    }

    private Task<SiteRequest?> LoadAsync(Guid id, CancellationToken ct) => db.SiteRequests
        .Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);

    private async Task<SiteRequestDto> ToDtoAsync(SiteRequest x, Guid? purchaseRequestId = null, CancellationToken ct = default)
    {
        if (purchaseRequestId is null)
        {
            purchaseRequestId = await purchaseRequestLinks.GetPurchaseRequestIdAsync(x.Id, ct).ConfigureAwait(false);
        }
        var price = await projects.EnsureAccessAsync(x.ProjectId, false, "procurement.price.view", ct).ConfigureAwait(false);
        return new SiteRequestDto(x.Id, x.RequestNo, x.ProjectId, x.WorkPackageId, x.ActivityId, x.ZoneId,
            x.ClientRequestId, x.RequestedBy, x.ConfirmedBy, x.NeededByDate, x.RequestType, x.Priority, x.Currency,
            x.Status, x.DecisionNote, x.Notes, x.Lines.OrderBy(line => line.LineNo).Select(line => new SiteRequestLineDto(
                line.Id, line.LineNo, line.CostCodeId, line.MaterialId, line.ItemDescription, line.Quantity,
                line.UnitCode, line.NeededByDate, price.IsSuccess ? line.EstimatedUnitPrice : null)).ToArray(), x.RowVersion,
            purchaseRequestId);
    }

    private static TimeZoneInfo ResolveTimeZone(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "Africa/Cairo" : id);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        }
    }

    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
    private static Error NotFound() => Error.NotFound("planning.site_request_not_found", PlanningErrorCodes.English("planning.site_request_not_found"));
}
