using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

internal sealed class ExceptionService(
    ReportingDbContext db,
    ITenantContext tenant,
    IProjectContext projects,
    IPendingApprovalQuery pendingApprovals,
    ExceptionRuleLoader ruleLoader,
    IExceptionEngine engine,
    IClock clock) : IExceptionService
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;

    public async Task<Result<IReadOnlyList<ExceptionDto>>> ListAsync(
        ExceptionFilter filter,
        bool includeCost,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        if (filter.ProjectId is Guid requestedProject)
        {
            var access = await projects
                .EnsureAccessAsync(requestedProject, false, ReportingPermissions.ExceptionView, ct)
                .ConfigureAwait(false);
            if (access.IsFailure)
            {
                return Result.Failure<IReadOnlyList<ExceptionDto>>(access.Error);
            }
        }

        var query = db.Exceptions.AsNoTracking();
        if (filter.ProjectId is Guid pid)
        {
            query = query.Where(x => x.ProjectId == pid);
        }

        var states = ParseStates(filter.State);
        if (states is not null)
        {
            query = query.Where(x => states.Contains(x.State));
        }

        if (!string.IsNullOrWhiteSpace(filter.Severity))
        {
            var severity = filter.Severity.Trim().ToLowerInvariant();
            query = query.Where(x => x.Severity == severity);
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var category = NormalizeCategory(filter.Category);
            query = query.Where(x => x.Category == category);
        }

        if (!includeCost)
        {
            query = query.Where(x => x.Category != ExceptionCategories.Cost && x.Category != ExceptionCategories.Approval);
        }

        var rows = await query.ToListAsync(ct).ConfigureAwait(false);
        var accessible = await FilterAccessibleProjectsAsync(
            rows.Select(x => x.ProjectId).Distinct(),
            ReportingPermissions.ExceptionView,
            ct).ConfigureAwait(false);

        var limit = Math.Clamp(filter.Limit ?? DefaultLimit, 1, MaxLimit);
        var visible = rows
            .Where(x => accessible.Contains(x.ProjectId))
            .OrderByDescending(x => ExceptionSeverities.Rank(x.Severity))
            .ThenByDescending(x => x.MeasureAmount ?? -1m)
            .ThenBy(x => x.FirstSeenAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToList();

        var tradeLookup = await LoadTradesAsync(visible, ct).ConfigureAwait(false);
        IReadOnlyList<ExceptionDto> result = [.. visible.Select(x => ToDto(x, includeCost, tradeLookup))];
        return Result.Success(result);
    }

    public async Task<Result<IReadOnlyList<ExceptionSummaryDto>>> GetSummaryAsync(
        Guid? projectId,
        bool includeCost,
        CancellationToken ct = default)
    {
        if (projectId is Guid requestedProject)
        {
            var access = await projects
                .EnsureAccessAsync(requestedProject, false, ReportingPermissions.ExceptionView, ct)
                .ConfigureAwait(false);
            if (access.IsFailure)
            {
                return Result.Failure<IReadOnlyList<ExceptionSummaryDto>>(access.Error);
            }
        }

        var query = db.Exceptions
            .AsNoTracking()
            .Where(x => x.State == ExceptionStates.Open || x.State == ExceptionStates.Acknowledged);

        if (projectId is Guid pid)
        {
            query = query.Where(x => x.ProjectId == pid);
        }

        if (!includeCost)
        {
            query = query.Where(x => x.Category != ExceptionCategories.Cost && x.Category != ExceptionCategories.Approval);
        }

        var rows = await query
            .Select(x => new { x.ProjectId, x.Severity, x.Category })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var accessible = await FilterAccessibleProjectsAsync(
            rows.Select(x => x.ProjectId).Distinct(),
            ReportingPermissions.ExceptionView,
            ct).ConfigureAwait(false);

        IReadOnlyList<ExceptionSummaryDto> summary =
        [
            .. rows
                .Where(x => accessible.Contains(x.ProjectId))
                .GroupBy(x => (x.Severity, x.Category))
                .Select(g => new ExceptionSummaryDto(g.Key.Severity, g.Key.Category, g.Count()))
                .OrderByDescending(x => ExceptionSeverities.Rank(x.Severity))
                .ThenBy(x => x.Category, StringComparer.Ordinal)
        ];

        return Result.Success(summary);
    }

    public async Task<Result<ExceptionDto>> GetByIdAsync(
        Guid id,
        bool includeCost,
        CancellationToken ct = default)
    {
        var entity = await db.Exceptions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);
        if (entity is null || (!includeCost && entity.Category is ExceptionCategories.Cost or ExceptionCategories.Approval))
        {
            return Result.Failure<ExceptionDto>(NotFound());
        }

        var access = await projects
            .EnsureAccessAsync(entity.ProjectId, false, ReportingPermissions.ExceptionView, ct)
            .ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<ExceptionDto>(
                access.Error.Type == ErrorType.NotFound ? NotFound() : access.Error);
        }

        var tradeLookup = await LoadTradesAsync([entity], ct).ConfigureAwait(false);
        return Result.Success(ToDto(entity, includeCost, tradeLookup));
    }

    public Task<Result<ExceptionDto>> AcknowledgeAsync(
        Guid id,
        Guid actorId,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default) =>
        MutateAsync(
            id,
            ReportingPermissions.ExceptionAcknowledge,
            expectedRowVersion,
            includeCost,
            entity => entity.Acknowledge(actorId, clock.UtcNow),
            ct);

    public Task<Result<ExceptionDto>> SnoozeAsync(
        Guid id,
        SnoozeExceptionRequest request,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        return MutateAsync(
            id,
            ReportingPermissions.ExceptionAcknowledge,
            expectedRowVersion,
            includeCost,
            entity => entity.Snooze(request.Until, request.Reason, today),
            ct);
    }

    public Task<Result<ExceptionDto>> DismissAsync(
        Guid id,
        Guid actorId,
        DismissExceptionRequest request,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return MutateAsync(
            id,
            ReportingPermissions.ExceptionDismiss,
            expectedRowVersion,
            includeCost,
            entity => entity.Dismiss(actorId, request.Reason),
            ct);
    }

    public async Task<Result<IReadOnlyList<ExceptionRuleDto>>> GetProjectRulesAsync(
        Guid projectId,
        CancellationToken ct = default)
    {
        var access = await projects
            .EnsureAccessAsync(projectId, false, ReportingPermissions.ExceptionRuleManage, ct)
            .ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<IReadOnlyList<ExceptionRuleDto>>(access.Error);
        }

        var effective = await ruleLoader.LoadForProjectAsync(projectId, ct).ConfigureAwait(false);
        return Result.Success(ToRuleDtos(effective));
    }

    public async Task<Result<IReadOnlyList<ExceptionRuleDto>>> UpdateProjectRulesAsync(
        Guid projectId,
        UpdateProjectExceptionRulesRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await projects
            .EnsureAccessAsync(projectId, false, ReportingPermissions.ExceptionRuleManage, ct)
            .ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<IReadOnlyList<ExceptionRuleDto>>(access.Error);
        }

        var inputs = request.Rules ?? [];
        foreach (var item in inputs)
        {
            if (string.IsNullOrWhiteSpace(item.RuleCode) || !ExceptionRules.TryGetDefinition(item.RuleCode, out _))
            {
                return Result.Failure<IReadOnlyList<ExceptionRuleDto>>(RuleNotFound());
            }

            if (item.IsEnabled == false && string.IsNullOrWhiteSpace(item.Reason))
            {
                return Result.Failure<IReadOnlyList<ExceptionRuleDto>>(Error.Validation(
                    ReportingErrorCodes.ExceptionReasonRequired,
                    ReportingErrorCodes.English(ReportingErrorCodes.ExceptionReasonRequired)));
            }
        }

        var tenantRules = await ruleLoader.LoadTenantRulesAsync(ct).ConfigureAwait(false);
        var existingOverrides = await db.ExceptionRuleOverrides
            .Where(x => x.ProjectId == projectId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var existingMap = existingOverrides.ToDictionary(x => x.RuleCode, StringComparer.Ordinal);

        var simulatedOverrides = existingOverrides
            .ToDictionary(
                x => x.RuleCode,
                x => new ProjectRuleOverrideConfig(x.RuleCode, x.IsEnabled, x.Threshold1, x.Threshold2, x.Reason),
                StringComparer.Ordinal);

        foreach (var item in inputs)
        {
            if (item.IsEnabled is null && item.Threshold1 is null && item.Threshold2 is null)
            {
                simulatedOverrides.Remove(item.RuleCode);
            }
            else
            {
                simulatedOverrides[item.RuleCode] = new ProjectRuleOverrideConfig(
                    item.RuleCode,
                    item.IsEnabled,
                    item.Threshold1,
                    item.Threshold2,
                    item.Reason?.Trim());
            }
        }

        var candidateResolved = ExceptionRules.Resolve(tenantRules, simulatedOverrides.Values);
        foreach (var effective in candidateResolved.Values)
        {
            var valid = ExceptionRules.ValidateEffective(effective);
            if (valid.IsFailure)
            {
                return Result.Failure<IReadOnlyList<ExceptionRuleDto>>(valid.Error);
            }
        }

        await using (var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false))
        {
            foreach (var item in inputs)
            {
                var clearOverride = item.IsEnabled is null && item.Threshold1 is null && item.Threshold2 is null;
                if (clearOverride)
                {
                    if (existingMap.TryGetValue(item.RuleCode, out var toRemove))
                    {
                        db.ExceptionRuleOverrides.Remove(toRemove);
                    }

                    continue;
                }

                if (existingMap.TryGetValue(item.RuleCode, out var row))
                {
                    row.IsEnabled = item.IsEnabled;
                    row.Threshold1 = item.Threshold1;
                    row.Threshold2 = item.Threshold2;
                    row.Reason = item.Reason?.Trim();
                }
                else
                {
                    db.ExceptionRuleOverrides.Add(new ExceptionRuleOverrideRow
                    {
                        TenantId = tenant.Current,
                        ProjectId = projectId,
                        RuleCode = item.RuleCode,
                        IsEnabled = item.IsEnabled,
                        Threshold1 = item.Threshold1,
                        Threshold2 = item.Threshold2,
                        Reason = item.Reason?.Trim()
                    });
                }
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        var asOf = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        await engine.EvaluateProjectAsync(projectId, asOf, ct).ConfigureAwait(false);

        return Result.Success(ToRuleDtos(candidateResolved));
    }

    public async Task<Result> SetTenantRuleAsync(
        string ruleCode,
        bool isEnabled,
        decimal threshold1,
        decimal? threshold2,
        Guid actorId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ruleCode) || !ExceptionRules.TryGetDefinition(ruleCode, out var definition))
        {
            return Result.Failure(RuleNotFound());
        }

        var simulated = ExceptionRules.Resolve([new TenantRuleConfig(ruleCode, isEnabled, threshold1, threshold2)]);
        var valid = ExceptionRules.ValidateEffective(simulated[ruleCode]);
        if (valid.IsFailure)
        {
            return valid;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var existing = await db.ExceptionRules
            .SingleOrDefaultAsync(x => x.RuleCode == ruleCode, ct)
            .ConfigureAwait(false);
        if (existing is null)
        {
            db.ExceptionRules.Add(new ExceptionRuleRow
            {
                TenantId = tenant.Current,
                RuleCode = ruleCode,
                IsEnabled = isEnabled,
                Severity = definition.DefaultSeverity,
                Threshold1 = threshold1,
                Threshold2 = threshold2,
                UpdatedBy = actorId,
                UpdatedAt = clock.UtcNow
            });
        }
        else
        {
            existing.IsEnabled = isEnabled;
            existing.Threshold1 = threshold1;
            existing.Threshold2 = threshold2;
            existing.UpdatedBy = actorId;
            existing.UpdatedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<ApprovalBacklogRowDto>>> GetApprovalBacklogAsync(
        ApprovalBacklogFilter filter,
        Guid? viewerUserId,
        bool includeCost,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var loaded = await LoadVisibleBacklogAsync(filter, viewerUserId, includeCost, ct).ConfigureAwait(false);
        return loaded.IsSuccess
            ? Result.Success<IReadOnlyList<ApprovalBacklogRowDto>>(loaded.Value)
            : Result.Failure<IReadOnlyList<ApprovalBacklogRowDto>>(loaded.Error);
    }

    public async Task<Result<IReadOnlyList<BacklogSummaryRowDto>>> GetApprovalBacklogSummaryAsync(
        string? groupBy,
        Guid? projectId,
        Guid? viewerUserId,
        CancellationToken ct = default)
    {
        var mode = string.IsNullOrWhiteSpace(groupBy) ? "recordtype" : groupBy.Trim().ToLowerInvariant();
        if (mode is not ("approver" or "recordtype" or "record_type" or "project"))
        {
            return Result.Failure<IReadOnlyList<BacklogSummaryRowDto>>(Error.Validation(
                ReportingErrorCodes.GroupByInvalid,
                ReportingErrorCodes.English(ReportingErrorCodes.GroupByInvalid)));
        }

        var loaded = await LoadVisibleBacklogAsync(
            new ApprovalBacklogFilter(ProjectId: projectId),
            viewerUserId,
            includeCost: false,
            ct).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return Result.Failure<IReadOnlyList<BacklogSummaryRowDto>>(loaded.Error);
        }

        var pairs = mode switch
        {
            "approver" => loaded.Value
                .SelectMany(row => row.ApproverIds.Distinct().Select(uid => (Key: uid.ToString("D"), Row: row))),
            "project" => loaded.Value
                .Select(row => (Key: row.ProjectId?.ToString("D") ?? "none", Row: row)),
            _ => loaded.Value
                .Select(row => (Key: row.RecordType, Row: row))
        };

        IReadOnlyList<BacklogSummaryRowDto> summary =
        [
            .. pairs
                .GroupBy(x => x.Key, StringComparer.Ordinal)
                .Select(g =>
                {
                    var items = g.Select(x => x.Row).ToList();
                    var avg = decimal.Round(items.Average(x => x.WaitingHours), 2, MidpointRounding.AwayFromZero);
                    var oldest = items.Max(x => x.WaitingHours);
                    return new BacklogSummaryRowDto(
                        g.Key,
                        items.Count,
                        items.Count(x => x.IsOverdue),
                        avg,
                        oldest);
                })
                .OrderByDescending(x => x.OverdueCount)
                .ThenByDescending(x => x.Count)
                .ThenBy(x => x.Key, StringComparer.Ordinal)
        ];

        return Result.Success(summary);
    }

    private async Task<Result<ExceptionDto>> MutateAsync(
        Guid id,
        string requiredPermission,
        int? expectedRowVersion,
        bool includeCost,
        Func<ReportingException, Result> apply,
        CancellationToken ct)
    {
        var entity = await db.Exceptions
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return Result.Failure<ExceptionDto>(NotFound());
        }

        var access = await projects
            .EnsureAccessAsync(entity.ProjectId, false, requiredPermission, ct)
            .ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<ExceptionDto>(
                access.Error.Type == ErrorType.NotFound ? NotFound() : access.Error);
        }

        if (expectedRowVersion is int expected && entity.RowVersion != expected)
        {
            return Result.Failure<ExceptionDto>(PreconditionFailed());
        }

        var mutation = apply(entity);
        if (mutation.IsFailure)
        {
            return Result.Failure<ExceptionDto>(mutation.Error);
        }

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ExceptionDto>(PreconditionFailed());
        }

        var tradeLookup = await LoadTradesAsync([entity], ct).ConfigureAwait(false);
        return Result.Success(ToDto(entity, includeCost, tradeLookup));
    }

    private async Task<Result<List<ApprovalBacklogRowDto>>> LoadVisibleBacklogAsync(
        ApprovalBacklogFilter filter,
        Guid? viewerUserId,
        bool includeCost,
        CancellationToken ct)
    {
        if (filter.ProjectId is Guid requestedProject)
        {
            var access = await projects
                .EnsureAccessAsync(requestedProject, false, ReportingPermissions.ApprovalBacklogView, ct)
                .ConfigureAwait(false);
            if (access.IsFailure)
            {
                return Result.Failure<List<ApprovalBacklogRowDto>>(access.Error);
            }
        }

        var pending = await pendingApprovals.ListAsync(ct).ConfigureAwait(false);
        if (filter.ProjectId is Guid pid)
        {
            pending = [.. pending.Where(x => x.ProjectId == pid)];
        }

        var distinctProjects = pending
            .Where(x => x.ProjectId is not null)
            .Select(x => x.ProjectId!.Value)
            .Distinct()
            .ToArray();

        var accessibleProjects = await FilterAccessibleProjectsAsync(
            distinctProjects,
            ReportingPermissions.ApprovalBacklogView,
            ct).ConfigureAwait(false);

        var visibleSet = await projects.GetVisibleProjectsAsync(ct).ConfigureAwait(false);
        var tenantRules = await ruleLoader.LoadTenantRulesAsync(ct).ConfigureAwait(false);
        var projectOverrides = await ruleLoader.LoadProjectOverridesAsync(distinctProjects, ct).ConfigureAwait(false);
        var defaultOverdueHours = ExceptionRules.ApprovalOverdueHours(ExceptionRules.Resolve(tenantRules));

        var overdueByProject = distinctProjects.ToDictionary(
            id => id,
            id => ExceptionRules.ApprovalOverdueHours(ExceptionRules.Resolve(tenantRules, projectOverrides[id])));

        var now = clock.UtcNow;
        var rows = new List<ApprovalBacklogRowDto>(pending.Count);

        foreach (var item in pending)
        {
            var isOwnApproval = viewerUserId is Guid uid && item.ApproverIds.Contains(uid);
            var canSee = item.ProjectId is Guid itemProject
                ? accessibleProjects.Contains(itemProject) || (filter.ProjectId is null && isOwnApproval)
                : visibleSet.HasViewAll || isOwnApproval;

            if (!canSee)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(filter.RecordType)
                && !string.Equals(item.RecordType, filter.RecordType.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (filter.ApproverUserId is Guid approver && !item.ApproverIds.Contains(approver))
            {
                continue;
            }

            if (filter.RequestedBy is Guid requester && item.RequestedBy != requester)
            {
                continue;
            }

            var waitingHours = decimal.Round(
                (decimal)Math.Max(0d, (now - item.RequestedAt).TotalHours),
                2,
                MidpointRounding.AwayFromZero);
            var thresholdHours = item.ProjectId is Guid p && overdueByProject.TryGetValue(p, out var projectHours)
                ? projectHours
                : defaultOverdueHours;
            var isOverdue = waitingHours > thresholdHours;

            if (filter.IsOverdue is bool overdueFilter && isOverdue != overdueFilter)
            {
                continue;
            }

            rows.Add(new ApprovalBacklogRowDto(
                item.InstanceId,
                item.RecordType,
                item.RecordId,
                item.ProjectId,
                includeCost ? item.Amount : null,
                includeCost ? item.Currency : null,
                item.RequestedBy,
                item.RequestedAt,
                item.ApproverIds,
                waitingHours,
                isOverdue));
        }

        rows.Sort((a, b) =>
        {
            var byWait = b.WaitingHours.CompareTo(a.WaitingHours);
            return byWait != 0 ? byWait : a.RequestedAt.CompareTo(b.RequestedAt);
        });

        return Result.Success(rows);
    }

    private async Task<HashSet<Guid>> FilterAccessibleProjectsAsync(
        IEnumerable<Guid> distinctProjectIds,
        string permission,
        CancellationToken ct)
    {
        var accessible = new HashSet<Guid>();
        foreach (var projectId in distinctProjectIds)
        {
            var access = await projects
                .EnsureAccessAsync(projectId, false, permission, ct)
                .ConfigureAwait(false);
            if (access.IsSuccess)
            {
                accessible.Add(projectId);
            }
        }

        return accessible;
    }

    private async Task<Dictionary<(Guid ProjectId, Guid WorkPackageId), (string? Code, string? NameAr)>> LoadTradesAsync(
        IReadOnlyCollection<ReportingException> rows,
        CancellationToken ct)
    {
        var wpIds = rows
            .Where(x => x.WorkPackageId is not null)
            .Select(x => x.WorkPackageId!.Value)
            .Distinct()
            .ToArray();
        if (wpIds.Length == 0)
        {
            return [];
        }

        var trades = await db.Trades
            .AsNoTracking()
            .Where(x => wpIds.Contains(x.WorkPackageId))
            .Select(x => new { x.ProjectId, x.WorkPackageId, x.Code, x.NameAr })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return trades.ToDictionary(
            x => (x.ProjectId, x.WorkPackageId),
            x => (x.Code, x.NameAr));
    }

    private static ExceptionDto ToDto(
        ReportingException row,
        bool includeCost,
        Dictionary<(Guid ProjectId, Guid WorkPackageId), (string? Code, string? NameAr)> trades)
    {
        (string? Code, string? NameAr) trade = default;
        if (row.WorkPackageId is Guid wpId)
        {
            trades.TryGetValue((row.ProjectId, wpId), out trade);
        }

        var (titleAr, titleEn) = ExceptionRules.FormatTitles(row.RuleCode, trade.Code, trade.NameAr);
        return new ExceptionDto(
            row.Id,
            row.RuleCode,
            row.Category,
            row.Severity,
            row.State,
            row.ProjectId,
            row.WorkPackageId,
            row.RefType,
            row.RefId,
            titleAr,
            titleEn,
            includeCost ? row.MeasureAmount : null,
            row.FirstSeenAt,
            row.LastSeenAt,
            row.SnoozedUntil,
            row.RowVersion,
            row.ResolvedAt,
            row.ResolvedReason,
            row.AcknowledgedBy,
            row.AcknowledgedAt,
            row.DismissedBy,
            row.DismissedReason,
            row.OwnerId,
            row.Explanation,
            row.DueAt);
    }

    private static IReadOnlyList<ExceptionRuleDto> ToRuleDtos(
        IReadOnlyDictionary<string, EffectiveExceptionRule> rules) =>
    [
        .. ExceptionRules.Catalog
            .Select(def => rules[def.RuleCode])
            .Select(r => new ExceptionRuleDto(
                r.RuleCode,
                r.Category,
                r.NameAr,
                r.NameEn,
                r.IsEnabled,
                r.Threshold1,
                r.Threshold2,
                r.IsOverridden,
                r.OverrideReason))
    ];

    private static string[]? ParseStates(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [ExceptionStates.Open, ExceptionStates.Acknowledged];
        }

        var trimmed = raw.Trim();
        if (string.Equals(trimmed, "all", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string NormalizeCategory(string raw)
    {
        var normalized = raw.Trim().ToLowerInvariant();
        return normalized == "approvals" ? ExceptionCategories.Approval : normalized;
    }

    private static Error NotFound() =>
        Error.NotFound(
            ReportingErrorCodes.ExceptionNotFound,
            ReportingErrorCodes.English(ReportingErrorCodes.ExceptionNotFound));

    private static Error RuleNotFound() =>
        Error.NotFound(
            ReportingErrorCodes.RuleNotFound,
            ReportingErrorCodes.English(ReportingErrorCodes.RuleNotFound));

    private static Error PreconditionFailed() =>
        Error.PreconditionFailed(
            "concurrency.precondition_failed",
            "The resource current version does not match the supplied If-Match precondition.");
}
