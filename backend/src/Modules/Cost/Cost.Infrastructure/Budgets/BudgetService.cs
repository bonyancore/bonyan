using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Cost.Infrastructure.Budgets;

/// <summary>
/// Budget use cases on top of <see cref="CostDbContext"/>. Submit is the only multi-service case: the
/// domain transition, the approval instance and the <c>BUD</c> number all happen on one connection and
/// one transaction, with the number allocated last (decision D-201-6).
/// </summary>
internal sealed class BudgetService(
    CostDbContext db,
    ICostBudgetPlatformGateway platform,
    IBudgetReferenceReader references,
    IProjectDirectory projects,
    ITenantContext tenantContext,
    IClock clock) : IBudgetService
{
    /// <summary>
    /// Used only when Core does not answer with a project that is accepting work; a budget otherwise
    /// takes its project's contract currency.
    /// </summary>
    private const string DefaultCurrency = "SAR";

    public async Task<Result<IReadOnlyList<BudgetSummaryDto>>> ListAsync(
        Guid projectId, bool includeAmounts, CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<BudgetSummaryDto>>(Error.Validation(
                CostErrorCodes.BudgetProjectRequired, "cost.error.budget_project_required"));
        }

        var rows = await db.Budgets.AsNoTracking()
            .Where(budget => budget.ProjectId == projectId)
            .OrderByDescending(budget => budget.Version)
            .ThenByDescending(budget => budget.CreatedAt)
            .Select(budget => new
            {
                budget.Id,
                budget.ProjectId,
                budget.Number,
                budget.Version,
                budget.SupersedesId,
                budget.ChangeReason,
                budget.Status,
                budget.IsCurrent,
                budget.TotalAmount,
                budget.Currency,
                budget.ApprovalInstanceId,
                budget.RowVersion,
                LineCount = budget.Lines.Count,
                budget.CreatedAt
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<BudgetSummaryDto> items = rows.Select(row => new BudgetSummaryDto(
            row.Id,
            row.ProjectId,
            row.Number,
            row.Version,
            row.SupersedesId,
            row.ChangeReason,
            row.Status.ToString().ToLowerInvariant(),
            row.IsCurrent,
            includeAmounts ? row.TotalAmount : null,
            row.Currency,
            row.ApprovalInstanceId,
            unchecked((int)row.RowVersion),
            row.LineCount,
            row.CreatedAt)).ToArray();

        return Result.Success(items);
    }

    public Task<Result<BudgetDto>> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync(id, includeAmounts: true, cancellationToken);

    public async Task<Result<BudgetDto>> GetAsync(
        Guid id, bool includeAmounts, CancellationToken cancellationToken = default)
    {
        var budget = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
        return budget is null
            ? Result.Failure<BudgetDto>(NotFound())
            : Result.Success(BudgetMapper.ToDto(budget, includeAmounts));
    }

    public async Task<Result<BudgetDto>> CreateAsync(
        Guid actorId, CreateBudgetRequest request, CancellationToken cancellationToken = default)
    {
        var tenant = tenantContext.Current;

        if (await db.Budgets.AnyAsync(
                b => b.ProjectId == request.ProjectId && b.Status == BudgetStatus.Draft,
                cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure<BudgetDto>(DraftExists());
        }

        var project = await projects
            .ValidateActiveAsync(request.ProjectId, cancellationToken)
            .ConfigureAwait(false);

        var budget = CostBudget.CreateDraft(
            Guid.CreateVersion7(), tenant, request.ProjectId,
            project.IsSuccess ? project.Value.ContractCurrency : DefaultCurrency);

        db.Budgets.Add(budget);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Two concurrent create requests: the partial unique index wins for one of them.
            return Result.Failure<BudgetDto>(DraftExists());
        }

        _ = actorId; // audited by the persistence interceptor
        return Result.Success(BudgetMapper.ToDto(budget));
    }

    public async Task<Result<BudgetDto>> CreateVersionAsync(
        Guid actorId, Guid sourceId, CreateBudgetRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenant = tenantContext.Current;
        var source = await LoadAsync(sourceId, cancellationToken).ConfigureAwait(false);

        if (source is null)
        {
            return Result.Failure<BudgetDto>(NotFound());
        }

        if (source.Status != BudgetStatus.Approved)
        {
            return Result.Failure<BudgetDto>(Error.Conflict(
                CostErrorCodes.InvalidStateTransition,
                "cost.error.invalid_state_transition"));
        }

        var reason = string.IsNullOrWhiteSpace(request.ChangeReason) ? null : request.ChangeReason.Trim();

        if (reason is null)
        {
            return Result.Failure<BudgetDto>(Error.Validation(
                CostErrorCodes.ReasonRequired, "cost.error.reason_required"));
        }

        if (await db.Budgets.AnyAsync(
                b => b.ProjectId == source.ProjectId && b.Status == BudgetStatus.Draft,
                cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure<BudgetDto>(DraftExists());
        }

        var next = CostBudget.CreateDraft(
            Guid.CreateVersion7(),
            tenant,
            source.ProjectId,
            source.Currency,
            source.Version + 1,
            source.Id,
            reason);

        var lines = source.Lines
            .Select(line => CostBudgetLine.Create(
                Guid.CreateVersion7(),
                tenant,
                next.Id,
                line.WorkPackageId,
                line.CostCodeId,
                line.Material,
                line.Labour,
                line.Subcontract,
                line.Equipment,
                line.Other,
                line.BudgetQty,
                line.BudgetUnitRate,
                line.UnitCode,
                line.ReferenceStatus))
            .ToList();

        next.ReplaceLines(lines);
        db.Budgets.Add(next);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Result.Failure<BudgetDto>(DraftExists());
        }

        _ = actorId;
        return Result.Success(BudgetMapper.ToDto(next));
    }

    public async Task<Result<BudgetDto>> ReplaceLinesAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, BulkBudgetLinesRequest request,
        CancellationToken cancellationToken = default)
    {
        var budget = await LoadAsync(id, cancellationToken).ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<BudgetDto>(NotFound());
        }

        if (TryPrecondition(budget, expectedRowVersion, out var preconditionError))
        {
            return Result.Failure<BudgetDto>(preconditionError!);
        }

        if (request.Lines is null)
        {
            return Result.Failure<BudgetDto>(Error.Validation(
                CostErrorCodes.LineInvalid, "cost.error.line_invalid"));
        }

        var tenant = tenantContext.Current;

        try
        {
            var created = request.Lines.Select(input => CostBudgetLine.Create(
                Guid.CreateVersion7(),
                tenant,
                budget.Id,
                input.WorkPackageId,
                input.CostCodeId,
                input.Material,
                input.Labour,
                input.Subcontract,
                input.Equipment,
                input.Other,
                input.BudgetQty,
                input.BudgetUnitRate,
                input.UnitCode)).ToList();

            await VerifyReferencesAsync(created, budget.ProjectId, cancellationToken).ConfigureAwait(false);
            budget.ReplaceLines(created);
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<BudgetDto>(FromDomain(violation));
        }

        return await SaveAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> RemoveLineAsync(
        Guid id, Guid lineId, uint? expectedRowVersion, CancellationToken cancellationToken = default)
    {
        var budget = await LoadAsync(id, cancellationToken).ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<BudgetDto>(NotFound());
        }

        if (TryPrecondition(budget, expectedRowVersion, out var preconditionError))
        {
            return Result.Failure<BudgetDto>(preconditionError!);
        }

        if (budget.Lines.All(line => line.Id != lineId))
        {
            return Result.Failure<BudgetDto>(Error.NotFound(
                CostErrorCodes.LineInvalid, "cost.error.line_invalid"));
        }

        var remaining = budget.Lines.Where(line => line.Id != lineId).ToList();

        try
        {
            budget.ReplaceLines(remaining);
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<BudgetDto>(FromDomain(violation));
        }

        return await SaveAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> SubmitAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default)
    {
        var budget = await LoadAsync(id, cancellationToken).ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<BudgetDto>(NotFound());
        }

        if (TryPrecondition(budget, expectedRowVersion, out var preconditionError))
        {
            return Result.Failure<BudgetDto>(preconditionError!);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            budget.Submit();
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<BudgetDto>(FromDomain(violation));
        }

        var connection = db.Database.GetDbConnection();
        var dbTransaction = transaction.GetDbTransaction();

        var approval = await platform.RequestBudgetApprovalAsync(
            connection, dbTransaction, actorId, budget.Id, budget.ProjectId,
            budget.TotalAmount, budget.Currency, cancellationToken).ConfigureAwait(false);

        if (!approval.IsSuccess)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<BudgetDto>(approval.Error);
        }

        // The number is the last allocation before the commit (BR-CST: no number without a budget).
        var number = await platform.AllocateBudgetNumberAsync(
            connection, dbTransaction, budget.Id, cancellationToken).ConfigureAwait(false);

        budget.AttachNumber(number);
        budget.AttachApprovalInstance(approval.Value);
        budget.MarkSubmittedBy(actorId, clock.UtcNow);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<BudgetDto>(StaleVersion());
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<BudgetDto>(Error.Conflict(
                CostErrorCodes.InvalidStateTransition, "cost.error.invalid_state_transition"));
        }

        return Result.Success(BudgetMapper.ToDto(budget));
    }

    public async Task<Result<BudgetDto>> CancelAsync(
        Guid id, uint? expectedRowVersion, CancellationToken cancellationToken = default)
    {
        var budget = await LoadAsync(id, cancellationToken).ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<BudgetDto>(NotFound());
        }

        if (TryPrecondition(budget, expectedRowVersion, out var preconditionError))
        {
            return Result.Failure<BudgetDto>(preconditionError!);
        }

        try
        {
            budget.Cancel();
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<BudgetDto>(FromDomain(violation));
        }

        return await SaveAsync(budget, cancellationToken).ConfigureAwait(false);
    }


    public async Task<Result<BudgetCompareResultDto>> CompareAsync(
        Guid fromId, Guid toId, bool includeAmounts, CancellationToken cancellationToken = default)
    {
        var from = await LoadAsync(fromId, cancellationToken).ConfigureAwait(false);
        var to = await LoadAsync(toId, cancellationToken).ConfigureAwait(false);

        if (from is null || to is null)
        {
            return Result.Failure<BudgetCompareResultDto>(NotFound());
        }

        if (from.ProjectId != to.ProjectId)
        {
            return Result.Failure<BudgetCompareResultDto>(Error.Validation(
                CostErrorCodes.BudgetCompareDifferentProjects,
                "cost.error.budget_compare_different_projects"));
        }

        var fromLines = from.Lines.ToDictionary(l => (l.WorkPackageId, l.CostCodeId));
        var toLines = to.Lines.ToDictionary(l => (l.WorkPackageId, l.CostCodeId));

        var keys = new HashSet<(Guid, Guid)>(fromLines.Keys);
        keys.UnionWith(toLines.Keys);

        var lines = new List<BudgetCompareLineDto>();
        foreach (var key in keys)
        {
            var hasFrom = fromLines.TryGetValue(key, out var f);
            var hasTo = toLines.TryGetValue(key, out var t);
            var baseTotal = hasFrom ? (includeAmounts ? f!.TotalAmount : (decimal?)null) : (decimal?)null;
            var otherTotal = hasTo ? (includeAmounts ? t!.TotalAmount : (decimal?)null) : (decimal?)null;

            decimal? delta = null;
            decimal? deltaPercent = null;
            string changeType;
            if (hasFrom && hasTo)
            {
                if (includeAmounts)
                {
                    delta = BudgetMath.Round4(t!.TotalAmount - f!.TotalAmount);
                    deltaPercent = f.TotalAmount != 0m
                        ? BudgetMath.Round4((delta.Value / f.TotalAmount) * 100m)
                        : null;
                }
                changeType = (delta == 0m || !includeAmounts) ? "unchanged" : "changed";
            }
            else if (hasFrom)
            {
                changeType = "removed";
                if (includeAmounts) { delta = -f!.TotalAmount; }
            }
            else
            {
                changeType = "added";
                if (includeAmounts) { delta = t!.TotalAmount; }
            }

            lines.Add(new BudgetCompareLineDto(
                key.Item1, key.Item2, baseTotal, otherTotal, delta, deltaPercent, changeType));
        }

        decimal? totalDelta = null;
        decimal? totalDeltaPercent = null;
        if (includeAmounts)
        {
            totalDelta = BudgetMath.Round4(to.TotalAmount - from.TotalAmount);
            totalDeltaPercent = from.TotalAmount != 0m
                ? BudgetMath.Round4((totalDelta.Value / from.TotalAmount) * 100m)
                : null;
        }

        return Result.Success(new BudgetCompareResultDto(fromId, toId, totalDelta, totalDeltaPercent, lines));
    }

    private async Task<Result<BudgetDto>> SaveAsync(CostBudget budget, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<BudgetDto>(StaleVersion());
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Result.Failure<BudgetDto>(Error.Conflict(
                CostErrorCodes.InvalidStateTransition, "cost.error.invalid_state_transition"));
        }

        return Result.Success(BudgetMapper.ToDto(budget));
    }

    /// <summary>
    /// Asks the Core catalogue which references exist and marks the rest unverified. A work package
    /// counts only when it is active <em>and</em> belongs to the budget's own project (BR-CST-03), so a
    /// line can never borrow another project's work package. A catalogue that cannot answer leaves
    /// every line unverified, and submit then refuses with <c>cost.reference_catalog_unavailable</c>
    /// instead of accepting an unchecked line.
    /// </summary>
    private async Task VerifyReferencesAsync(
        IReadOnlyList<CostBudgetLine> lines,
        Guid projectId,
        CancellationToken cancellationToken)
    {
        var workPackages = lines.Select(line => line.WorkPackageId).Distinct().ToList();
        var costCodes = lines.Select(line => line.CostCodeId).Distinct().ToList();

        BudgetReferenceSnapshot snapshot;

        try
        {
            snapshot = await references.ReadAsync(workPackages, costCodes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        foreach (var line in lines)
        {
            if (snapshot.WorkPackageBelongsTo(line.WorkPackageId, projectId)
                && snapshot.CostCodeIds.Contains(line.CostCodeId))
            {
                line.MarkVerified();
            }
        }
    }

    private Task<CostBudget?> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        db.Budgets
            .Include(budget => budget.Lines)
            .FirstOrDefaultAsync(budget => budget.Id == id, cancellationToken);

    private static bool TryPrecondition(CostBudget budget, uint? expected, out Error? error)
    {
        if (expected is { } version && budget.RowVersion != version)
        {
            error = StaleVersion();
            return true;
        }

        error = null;
        return false;
    }

    private static Error NotFound() =>
        Error.NotFound(CostErrorCodes.BudgetNotFound, "cost.error.budget_not_found");

    private static Error DraftExists() =>
        Error.Conflict(CostErrorCodes.DraftExists, "cost.error.draft_exists");

    private static Error StaleVersion() =>
        Error.PreconditionFailed("platform.precondition_failed", "platform.error.precondition_failed");

    private static Error FromDomain(DomainRuleViolation violation) => violation.Code switch
    {
        CostErrorCodes.BudgetNotFound => NotFound(),
        CostErrorCodes.DraftExists => DraftExists(),
        CostErrorCodes.InvalidStateTransition => Error.Conflict(violation.Code, "cost.error.invalid_state_transition"),
        CostErrorCodes.BudgetNotEditable => Error.Conflict(violation.Code, "cost.error.budget_not_editable"),
        _ => Error.Validation(violation.Code, $"cost.error.{violation.Code.Replace("cost.", string.Empty)}")
    };

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: "23505" };
}
