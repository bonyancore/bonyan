using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Domain.Approvals;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// PLT-208/PLT-216a approval slice: deterministic policy and amount routing, ordered multi-step
/// chains (<c>any</c>/<c>all</c>/<c>n_of</c>), immutable snapshots, server-side segregation of
/// duties, row-version concurrency and append-only decisions. The owning module's business
/// aggregate is never touched; outcomes leave through the outbox.
/// </summary>
public sealed class PostgresApprovalService : IApprovalService, IPendingApprovalQuery, IApprovalTrendQuery
{
    private const int MaxCommentLength = 2000;

    private readonly string _connectionString;
    private readonly ITenantContext _tenantContext;
    private readonly IApproverDirectory _directory;
    private readonly TimeProvider _clock;
    private readonly IAuditLog? _auditLog;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public PostgresApprovalService(
        IConfiguration configuration,
        ITenantContext tenantContext,
        IApproverDirectory directory,
        TimeProvider? clock = null,
        IAuditLog? auditLog = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _clock = clock ?? TimeProvider.System;
        _auditLog = auditLog;
    }

    private sealed record RoutedStep(int Order, ApprovalStepSpec Spec, string RuleMode, int? NOf, Guid[] ApproverIds);

    private sealed record ActiveStepRow(
        Guid Id,
        int Order,
        string Status,
        string RuleMode,
        int? NOf,
        Guid[] ApproverIds);

    private sealed record NextStepRow(Guid Id, int Order, Guid[] ApproverIds);

    private sealed record DelegationLink(Guid DelegatorId, Guid DelegateId, string? Scope);

    public async Task<Result<ApprovalInstanceDto>> RequestAsync(
        CreateApprovalRequestRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var result = await RequestInTransactionAsync(
            connection, transaction, request, actorId, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    internal async Task<Result<ApprovalInstanceDto>> RequestInTransactionAsync(
        DbConnection connection,
        DbTransaction transaction,
        CreateApprovalRequestRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(request);

        if (connection.State != ConnectionState.Open)
        {
            return Result.Failure<ApprovalInstanceDto>(InvalidState(
                "The shared database connection is not open."));
        }

        var validation = ValidateRequest(request, actorId);
        if (validation is not null)
        {
            return Result.Failure<ApprovalInstanceDto>(validation);
        }

        var tenantId = CurrentTenant();
        var policies = await LoadPoliciesAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var match = ApprovalPolicyMatcher.Match(
            policies,
            new ApprovalMatchInput(
                request.RecordType,
                request.Amount,
                request.Currency,
                request.ProjectId,
                request.Trade,
                DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime)));

        if (match.IsFailure)
        {
            return Result.Failure<ApprovalInstanceDto>(match.Error);
        }

        var policy = match.Value;
        var selectedSteps = ApprovalChainRules.SelectApplicableSteps(policy.Steps, request.Amount);
        if (selectedSteps.Count == 0)
        {
            return Result.Failure<ApprovalInstanceDto>(InvalidState(
                "No approval step applies to this request amount."));
        }

        var routed = new List<RoutedStep>(selectedSteps.Count);
        for (var index = 0; index < selectedSteps.Count; index++)
        {
            var spec = selectedSteps[index];
            var ruleMode = ApprovalChainRules.NormalizeRuleMode(spec.RuleMode);
            if (!ApprovalChainRules.IsSupportedRuleMode(ruleMode))
            {
                return Result.Failure<ApprovalInstanceDto>(InvalidState(
                    $"Approval step {index + 1} uses an unsupported rule mode '{spec.RuleMode}'."));
            }

            var nOf = ruleMode == ApprovalRuleModes.NOf ? spec.NOf : null;
            if (ruleMode == ApprovalRuleModes.NOf && (nOf is null || nOf < 1))
            {
                return Result.Failure<ApprovalInstanceDto>(InvalidState(
                    $"Approval step {index + 1} requires a positive n_of value."));
            }

            var resolved = await ResolveApproversAsync(tenantId, request, spec, cancellationToken)
                .ConfigureAwait(false);
            var distinct = resolved.Where(id => id != Guid.Empty).Distinct().ToArray();
            var eligible = distinct.Where(id => id != actorId).ToArray();
            if (eligible.Length == 0)
            {
                return Result.Failure<ApprovalInstanceDto>(
                    distinct.Contains(actorId) || spec.ApproverIds.Contains(actorId)
                        ? SelfApprovalDenied()
                        : InvalidState($"No eligible approver is configured for approval step {index + 1}."));
            }

            if (ruleMode == ApprovalRuleModes.NOf && nOf!.Value > eligible.Length)
            {
                return Result.Failure<ApprovalInstanceDto>(InvalidState(
                    $"Approval step {index + 1} requires {nOf} approvals but only {eligible.Length} eligible approvers exist."));
            }

            routed.Add(new RoutedStep(index + 1, spec, ruleMode, nOf, eligible));
        }

        var instanceId = Guid.CreateVersion7();
        var recordNumber = string.IsNullOrWhiteSpace(request.RecordNumber)
            ? null
            : request.RecordNumber.Trim();

        try
        {
            await using (var insert = Command(connection, transaction, """
                INSERT INTO platform.approval_instances
                    (id, tenant_id, record_type, record_id, record_number, project_id, requester_id, status,
                     policy_id, policy_code, policy_version, amount, currency, context, current_step)
                VALUES
                    (@id, @tenantId, @recordType, @recordId, @recordNumber, @projectId, @requesterId, 'pending',
                     @policyId, @policyCode, @policyVersion, @amount, @currency, @context::jsonb, 1);
                """))
            {
                Add(insert, "id", instanceId);
                Add(insert, "tenantId", tenantId);
                Add(insert, "recordType", request.RecordType);
                Add(insert, "recordId", request.RecordId);
                Add(insert, "recordNumber", (object?)recordNumber ?? DBNull.Value);
                Add(insert, "projectId", (object?)request.ProjectId ?? DBNull.Value);
                Add(insert, "requesterId", actorId);
                Add(insert, "policyId", policy.Id);
                Add(insert, "policyCode", policy.Code);
                Add(insert, "policyVersion", policy.Version);
                Add(insert, "amount", request.Amount);
                Add(insert, "currency", request.Currency.ToUpperInvariant());
                Add(insert, "context", (object?)request.Context ?? DBNull.Value);
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var requestedAt = _clock.GetUtcNow();
            foreach (var step in routed)
            {
                var stepStatus = step.Order == 1 ? "pending" : "waiting";
                await using var insertStep = Command(connection, transaction, """
                    INSERT INTO platform.approval_steps
                        (id, tenant_id, instance_id, step_order, status, approver_ids, rule_mode, n_of,
                         timeout_hours, escalation_approver_ids, activated_at)
                    VALUES
                        (@id, @tenantId, @instanceId, @order, @status, @approvers, @ruleMode, @nOf,
                         @timeoutHours, @escalationApprovers, @activatedAt);
                    """);
                Add(insertStep, "id", Guid.CreateVersion7());
                Add(insertStep, "tenantId", tenantId);
                Add(insertStep, "instanceId", instanceId);
                Add(insertStep, "order", step.Order);
                Add(insertStep, "status", stepStatus);
                AddApprovers(insertStep, step.ApproverIds);
                Add(insertStep, "ruleMode", step.RuleMode);
                Add(insertStep, "nOf", (object?)step.NOf ?? DBNull.Value);
                Add(insertStep, "timeoutHours", (object?)step.Spec.TimeoutHours ?? DBNull.Value);
                AddNullableApprovers(insertStep, "escalationApprovers", step.Spec.EscalationApproverIds?.ToArray());
                Add(insertStep, "activatedAt", stepStatus == "pending" ? requestedAt : DBNull.Value);
                await insertStep.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await PublishAsync(
                connection, transaction, ApprovalRequestedEventV1.EventTypeName, instanceId, tenantId,
                request, actorId, "pending", routed[0].ApproverIds, actorId, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Conflict(
                PlatformErrorCodes.ApprovalInvalidState,
                "An open approval instance already exists for this record."));
        }

        var created = await LoadInstanceAsync(connection, transaction, instanceId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return Result.Success(created!);
    }

    public async Task<ApprovalInstanceDto?> GetAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var dto = await LoadInstanceAsync(connection, transaction, instanceId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public async Task<IReadOnlyList<ApprovalDecisionDto>> ListDecisionsAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var items = new List<ApprovalDecisionDto>();
        await using (var command = Command(connection, transaction, """
            SELECT id, instance_id, actor_id, action, comment, decided_at
            FROM platform.approval_decisions
            WHERE tenant_id = @tenantId AND instance_id = @instanceId
            ORDER BY decided_at ASC, id ASC;
            """))
        {
            Add(command, "tenantId", tenantId);
            Add(command, "instanceId", instanceId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(new ApprovalDecisionDto(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetGuid(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetFieldValue<DateTimeOffset>(5)));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return items;
    }

    public async Task<IReadOnlyList<PendingApprovalDto>> ListAsync(CancellationToken ct = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, ct).ConfigureAwait(false);

        var items = new List<PendingApprovalDto>();
        await using (var command = Command(connection, transaction, """
            SELECT i.id, i.record_type, i.record_id, i.project_id, i.amount, i.currency,
                   i.requester_id, i.requested_at, i.row_version, s.approver_ids,
                   i.status, i.policy_code, i.policy_version, s.status
            FROM platform.approval_instances i
            LEFT JOIN LATERAL (
                SELECT st.approver_ids, st.status
                FROM platform.approval_steps st
                WHERE st.instance_id = i.id
                  AND st.step_order = i.current_step
                  AND st.status = 'pending'
                ORDER BY st.step_order ASC
                LIMIT 1
            ) s ON true
            WHERE i.tenant_id = @tenantId AND i.status = 'pending'
            ORDER BY i.requested_at ASC, i.id ASC;
            """))
        {
            Add(command, "tenantId", tenantId);
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                items.Add(new PendingApprovalDto(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetGuid(2),
                    reader.IsDBNull(3) ? null : reader.GetGuid(3),
                    reader.GetDecimal(4),
                    reader.GetString(5).Trim(),
                    reader.GetGuid(6),
                    reader.GetFieldValue<DateTimeOffset>(7),
                    reader.GetInt32(8),
                    reader.IsDBNull(9) ? [] : reader.GetFieldValue<Guid[]>(9),
                    reader.GetString(10),
                    reader.GetString(11),
                    reader.GetInt32(12),
                    reader.IsDBNull(13) ? null : reader.GetString(13)));
            }
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return items;
    }

    public async Task<IReadOnlyList<int>> GetOpenCountsAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken ct = default)
    {
        if (asOfDates.Count == 0)
            return [];

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, ct).ConfigureAwait(false);

        var spans = new List<(DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt)>();
        await using (var command = Command(connection, transaction, """
            SELECT requested_at, decided_at
            FROM platform.approval_instances
            WHERE tenant_id = @tenantId AND project_id = @projectId;
            """))
        {
            Add(command, "tenantId", tenantId);
            Add(command, "projectId", projectId);
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                spans.Add((
                    reader.GetFieldValue<DateTimeOffset>(0),
                    reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1)));
            }
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        if (spans.Count == 0)
            return [];

        return asOfDates.Select(date =>
        {
            var endOfDay = new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            return spans.Count(x => x.RequestedAt < endOfDay && (x.DecidedAt is null || x.DecidedAt >= endOfDay));
        }).ToArray();
    }

    public async Task<Result<ApprovalInstanceDto>> DecideAsync(
        Guid instanceId,
        bool approve,
        string? comment,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        if (!approve && string.IsNullOrWhiteSpace(comment))
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Validation(
                PlatformErrorCodes.ApprovalReasonRequired,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalReasonRequired)));
        }

        if (comment is { Length: > MaxCommentLength })
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Validation(
                PlatformErrorCodes.ApprovalReasonRequired, "The comment is too long."));
        }

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var instance = await LoadInstanceAsync(
            connection, transaction, instanceId, forUpdate: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (instance is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(NotFound());
        }

        if (!string.Equals(instance.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(AlreadyDecided());
        }

        if (instance.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
        }

        // PLT-216a: explicit segregation-of-duties error before approver membership so the
        // requester always gets the self-approval code, even when they are not listed as approver.
        if (instance.RequestedBy == actorId)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(SelfApprovalDenied());
        }

        var activeStep = await LoadActiveStepAsync(
            connection, transaction, tenantId, instanceId, instance.CurrentStep, cancellationToken)
            .ConfigureAwait(false);
        if (activeStep is null ||
            !string.Equals(activeStep.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(AlreadyDecided());
        }

        var now = _clock.GetUtcNow();
        var isDirectApprover = activeStep.ApproverIds.Contains(actorId);
        if (!isDirectApprover)
        {
            var delegatedFrom = await FindActiveDelegatorAsync(
                connection, transaction, tenantId, actorId, activeStep.ApproverIds,
                instance.RecordType, now, cancellationToken).ConfigureAwait(false);
            if (delegatedFrom is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<ApprovalInstanceDto>(Error.Forbidden(
                    PlatformErrorCodes.ApprovalNotApprover,
                    PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotApprover)));
            }
        }

        if (await HasVotedAsync(connection, transaction, tenantId, activeStep.Id, actorId, cancellationToken)
                .ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(DuplicateVote());
        }
        var action = approve ? "approve" : "reject";
        try
        {
            await using (var decision = Command(connection, transaction, """
                INSERT INTO platform.approval_decisions
                    (id, tenant_id, instance_id, step_id, actor_id, action, comment, decided_at)
                VALUES (@id, @tenantId, @instanceId, @stepId, @actorId, @action, @comment, @now);
                """))
            {
                Add(decision, "id", Guid.CreateVersion7());
                Add(decision, "tenantId", tenantId);
                Add(decision, "instanceId", instanceId);
                Add(decision, "stepId", activeStep.Id);
                Add(decision, "actorId", actorId);
                Add(decision, "action", action);
                Add(decision, "comment", (object?)comment ?? DBNull.Value);
                Add(decision, "now", now);
                await decision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(DuplicateVote());
        }

        var requestSnapshot = RequestSnapshot(instance);

        if (!approve)
        {
            await ExecuteAsync(connection, transaction, """
                UPDATE platform.approval_steps
                SET status = 'rejected', decided_by = @actorId, decided_at = @now, comment = @comment
                WHERE id = @stepId;
                """, cmd =>
            {
                Add(cmd, "actorId", actorId);
                Add(cmd, "now", now);
                Add(cmd, "comment", (object?)comment ?? DBNull.Value);
                Add(cmd, "stepId", activeStep.Id);
            }, cancellationToken).ConfigureAwait(false);

            await ExecuteAsync(connection, transaction, """
                UPDATE platform.approval_instances
                SET status = 'rejected', decided_at = @now, decided_by = @actorId,
                    row_version = row_version + 1
                WHERE id = @id;
                """, cmd =>
            {
                Add(cmd, "now", now);
                Add(cmd, "actorId", actorId);
                Add(cmd, "id", instanceId);
            }, cancellationToken).ConfigureAwait(false);

            await PublishAsync(
                connection, transaction, ApprovalOutcomeEvent.RejectedEventType, instanceId, tenantId,
                requestSnapshot, actorId, "rejected", [], instance.RequestedBy, cancellationToken, comment)
                .ConfigureAwait(false);
        }
        else
        {
            var approvalCount = await CountStepApprovalsAsync(
                connection, transaction, tenantId, activeStep.Id, cancellationToken).ConfigureAwait(false);
            var approverCount = activeStep.ApproverIds.Distinct().Count();
            var required = ApprovalChainRules.RequiredApprovals(
                activeStep.RuleMode, activeStep.NOf, approverCount);

            if (required <= 0)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<ApprovalInstanceDto>(InvalidState(
                    "The active approval step has an invalid approval requirement."));
            }

            if (approvalCount < required)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE platform.approval_instances
                    SET row_version = row_version + 1
                    WHERE id = @id;
                    """, cmd => Add(cmd, "id", instanceId), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE platform.approval_steps
                    SET status = 'approved', decided_by = @actorId, decided_at = @now, comment = @comment
                    WHERE id = @stepId;
                    """, cmd =>
                {
                    Add(cmd, "actorId", actorId);
                    Add(cmd, "now", now);
                    Add(cmd, "comment", (object?)comment ?? DBNull.Value);
                    Add(cmd, "stepId", activeStep.Id);
                }, cancellationToken).ConfigureAwait(false);

                var nextStep = await LoadNextWaitingStepAsync(
                    connection, transaction, tenantId, instanceId, activeStep.Order, cancellationToken)
                    .ConfigureAwait(false);

                if (nextStep is not null)
                {
                    await ExecuteAsync(connection, transaction, """
                        UPDATE platform.approval_steps
                        SET status = 'pending', activated_at = @now
                        WHERE id = @nextId AND status = 'waiting';
                        """, cmd =>
                    {
                        Add(cmd, "nextId", nextStep.Id);
                        Add(cmd, "now", now);
                    }, cancellationToken).ConfigureAwait(false);

                    await ExecuteAsync(connection, transaction, """
                        UPDATE platform.approval_instances
                        SET current_step = @nextOrder, row_version = row_version + 1
                        WHERE id = @id;
                        """, cmd =>
                    {
                        Add(cmd, "nextOrder", nextStep.Order);
                        Add(cmd, "id", instanceId);
                    }, cancellationToken).ConfigureAwait(false);

                    await PublishAsync(
                        connection, transaction, ApprovalRequestedEventV1.EventTypeName, instanceId, tenantId,
                        requestSnapshot, actorId, "pending", nextStep.ApproverIds, instance.RequestedBy,
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await ExecuteAsync(connection, transaction, """
                        UPDATE platform.approval_instances
                        SET status = 'approved', decided_at = @now, decided_by = @actorId,
                            row_version = row_version + 1
                        WHERE id = @id;
                        """, cmd =>
                    {
                        Add(cmd, "now", now);
                        Add(cmd, "actorId", actorId);
                        Add(cmd, "id", instanceId);
                    }, cancellationToken).ConfigureAwait(false);

                    await PublishAsync(
                        connection, transaction, ApprovalOutcomeEvent.ApprovedEventType, instanceId, tenantId,
                        requestSnapshot, actorId, "approved", [], instance.RequestedBy, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }

        // Load the updated aggregate before commit: the tenant GUC is transaction-local, so a
        // post-commit read under role app would see zero rows through RLS.
        var updated = await LoadInstanceAsync(
            connection, transaction, instanceId, cancellationToken: cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(updated!);
    }

    public async Task<Result<ApprovalInstanceDto>> ReturnAsync(
        Guid instanceId,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        var validation = ValidateActionReason(reason);
        if (validation is not null)
        {
            return Result.Failure<ApprovalInstanceDto>(validation);
        }

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var instance = await LoadInstanceAsync(
            connection, transaction, instanceId, forUpdate: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (instance is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(NotFound());
        }

        if (!string.Equals(instance.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (instance.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
        }

        if (instance.RequestedBy == actorId)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(SelfApprovalDenied());
        }

        var now = _clock.GetUtcNow();
        var activeStep = await LoadActiveStepAsync(
            connection, transaction, tenantId, instanceId, instance.CurrentStep, cancellationToken)
            .ConfigureAwait(false);
        if (activeStep is null || !string.Equals(activeStep.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (!await IsEligibleActorAsync(
                connection, transaction, tenantId, actorId, activeStep.ApproverIds, instance.RecordType, now, cancellationToken)
                .ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.Forbidden(
                PlatformErrorCodes.ApprovalNotApprover,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotApprover)));
        }

        if (await CountStepVotesAsync(connection, transaction, tenantId, activeStep.Id, cancellationToken)
                .ConfigureAwait(false) > 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        await using (var decision = Command(connection, transaction, """
            INSERT INTO platform.approval_decisions
                (id, tenant_id, instance_id, step_id, actor_id, action, comment, decided_at)
            VALUES (@id, @tenantId, @instanceId, @stepId, @actorId, 'return', @comment, @now);
            """))
        {
            Add(decision, "id", Guid.CreateVersion7());
            Add(decision, "tenantId", tenantId);
            Add(decision, "instanceId", instanceId);
            Add(decision, "stepId", activeStep.Id);
            Add(decision, "actorId", actorId);
            Add(decision, "comment", reason!.Trim());
            Add(decision, "now", now);
            await decision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_steps
            SET status = 'returned', decided_by = @actorId, decided_at = @now, comment = @comment
            WHERE id = @stepId;
            """, cmd =>
        {
            Add(cmd, "actorId", actorId);
            Add(cmd, "now", now);
            Add(cmd, "comment", reason.Trim());
            Add(cmd, "stepId", activeStep.Id);
        }, cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_steps
            SET status = 'cancelled'
            WHERE tenant_id = @tenantId AND instance_id = @instanceId AND status = 'waiting';
            """, cmd =>
        {
            Add(cmd, "tenantId", tenantId);
            Add(cmd, "instanceId", instanceId);
        }, cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_instances
            SET status = 'returned', decided_at = @now, decided_by = @actorId,
                row_version = row_version + 1
            WHERE id = @id;
            """, cmd =>
        {
            Add(cmd, "now", now);
            Add(cmd, "actorId", actorId);
            Add(cmd, "id", instanceId);
        }, cancellationToken).ConfigureAwait(false);

        await PublishAsync(
            connection, transaction, ApprovalOutcomeEvent.ReturnedEventType, instanceId, tenantId,
            RequestSnapshot(instance), actorId, "returned", [], instance.RequestedBy, cancellationToken, reason.Trim())
            .ConfigureAwait(false);

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, "approval_instance", instanceId,
            "approval.returned",
            new { status = instance.Status, stepOrder = activeStep.Order },
            new { status = "returned", stepOrder = activeStep.Order, reason = reason.Trim() },
            reason.Trim(), cancellationToken).ConfigureAwait(false);

        var updated = await LoadInstanceAsync(connection, transaction, instanceId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(updated!);
    }

    public async Task<Result<ApprovalInstanceDto>> ReassignAsync(
        Guid instanceId,
        Guid newApproverId,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        var validation = ValidateActionReason(reason);
        if (validation is not null)
        {
            return Result.Failure<ApprovalInstanceDto>(validation);
        }

        if (newApproverId == Guid.Empty)
        {
            return Result.Failure<ApprovalInstanceDto>(InvalidStateValidation("A new approver is required."));
        }

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var instance = await LoadInstanceAsync(
            connection, transaction, instanceId, forUpdate: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (instance is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(NotFound());
        }

        if (!string.Equals(instance.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (instance.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
        }

        if (instance.RequestedBy == actorId)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(SelfApprovalDenied());
        }

        if (newApproverId == instance.RequestedBy)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(SelfApprovalDenied());
        }

        var now = _clock.GetUtcNow();
        var activeStep = await LoadActiveStepAsync(
            connection, transaction, tenantId, instanceId, instance.CurrentStep, cancellationToken)
            .ConfigureAwait(false);
        if (activeStep is null || !string.Equals(activeStep.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (!await IsEligibleActorAsync(
                connection, transaction, tenantId, actorId, activeStep.ApproverIds, instance.RecordType, now, cancellationToken)
                .ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.Forbidden(
                PlatformErrorCodes.ApprovalNotApprover,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotApprover)));
        }

        if (newApproverId == actorId)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (await CountStepVotesAsync(connection, transaction, tenantId, activeStep.Id, cancellationToken)
                .ConfigureAwait(false) > 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        await using (var decision = Command(connection, transaction, """
            INSERT INTO platform.approval_decisions
                (id, tenant_id, instance_id, step_id, actor_id, action, comment, decided_at)
            VALUES (@id, @tenantId, @instanceId, @stepId, @actorId, 'reassign', @comment, @now);
            """))
        {
            Add(decision, "id", Guid.CreateVersion7());
            Add(decision, "tenantId", tenantId);
            Add(decision, "instanceId", instanceId);
            Add(decision, "stepId", activeStep.Id);
            Add(decision, "actorId", actorId);
            Add(decision, "comment", reason!.Trim());
            Add(decision, "now", now);
            await decision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var updateStep = Command(connection, transaction, """
            UPDATE platform.approval_steps
            SET approver_ids = @approvers,
                rule_mode = 'any',
                n_of = NULL,
                activated_at = @now,
                reminded_at = NULL,
                escalated_at = NULL
            WHERE id = @stepId;
            """))
        {
            AddApprovers(updateStep, [newApproverId]);
            Add(updateStep, "now", now);
            Add(updateStep, "stepId", activeStep.Id);
            await updateStep.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_instances
            SET row_version = row_version + 1
            WHERE id = @id;
            """, cmd => Add(cmd, "id", instanceId), cancellationToken).ConfigureAwait(false);

        await PublishAsync(
            connection, transaction, ApprovalRequestedEventV1.EventTypeName, instanceId, tenantId,
            RequestSnapshot(instance), actorId, "pending", [newApproverId], instance.RequestedBy,
            cancellationToken).ConfigureAwait(false);

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, "approval_instance", instanceId,
            "approval.reassigned",
            new { approverIds = activeStep.ApproverIds, stepOrder = activeStep.Order },
            new { approverIds = new[] { newApproverId }, stepOrder = activeStep.Order, reason = reason.Trim() },
            reason.Trim(), cancellationToken).ConfigureAwait(false);

        var updated = await LoadInstanceAsync(connection, transaction, instanceId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(updated!);
    }

    public async Task<Result<ApprovalInstanceDto>> CancelAsync(
        Guid instanceId,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ApprovalInstanceDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        var validation = ValidateActionReason(reason);
        if (validation is not null)
        {
            return Result.Failure<ApprovalInstanceDto>(validation);
        }

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var instance = await LoadInstanceAsync(
            connection, transaction, instanceId, forUpdate: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (instance is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(NotFound());
        }

        if (!string.Equals(instance.Status, "pending", StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (instance.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
        }

        var now = _clock.GetUtcNow();
        var activeStep = await LoadActiveStepAsync(
            connection, transaction, tenantId, instanceId, instance.CurrentStep, cancellationToken)
            .ConfigureAwait(false);
        if (activeStep is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(InvalidStateConflict());
        }

        if (instance.RequestedBy != actorId &&
            !await IsEligibleActorAsync(
                connection, transaction, tenantId, actorId, activeStep.ApproverIds, instance.RecordType, now, cancellationToken)
                .ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalInstanceDto>(Error.Forbidden(
                PlatformErrorCodes.ApprovalNotAllowed,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotAllowed)));
        }

        await using (var decision = Command(connection, transaction, """
            INSERT INTO platform.approval_decisions
                (id, tenant_id, instance_id, step_id, actor_id, action, comment, decided_at)
            VALUES (@id, @tenantId, @instanceId, @stepId, @actorId, 'cancel', @comment, @now);
            """))
        {
            Add(decision, "id", Guid.CreateVersion7());
            Add(decision, "tenantId", tenantId);
            Add(decision, "instanceId", instanceId);
            Add(decision, "stepId", activeStep.Id);
            Add(decision, "actorId", actorId);
            Add(decision, "comment", reason!.Trim());
            Add(decision, "now", now);
            await decision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_steps
            SET status = 'cancelled'
            WHERE tenant_id = @tenantId AND instance_id = @instanceId
              AND status IN ('pending', 'waiting');
            """, cmd =>
        {
            Add(cmd, "tenantId", tenantId);
            Add(cmd, "instanceId", instanceId);
        }, cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_instances
            SET status = 'cancelled', decided_at = @now, decided_by = @actorId,
                row_version = row_version + 1
            WHERE id = @id;
            """, cmd =>
        {
            Add(cmd, "now", now);
            Add(cmd, "actorId", actorId);
            Add(cmd, "id", instanceId);
        }, cancellationToken).ConfigureAwait(false);

        await PublishAsync(
            connection, transaction, ApprovalOutcomeEvent.CancelledEventType, instanceId, tenantId,
            RequestSnapshot(instance), actorId, "cancelled", [], instance.RequestedBy, cancellationToken, reason.Trim())
            .ConfigureAwait(false);

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, "approval_instance", instanceId,
            "approval.cancelled",
            new { status = instance.Status, stepOrder = activeStep.Order },
            new { status = "cancelled", stepOrder = activeStep.Order, reason = reason.Trim() },
            reason.Trim(), cancellationToken).ConfigureAwait(false);

        var updated = await LoadInstanceAsync(connection, transaction, instanceId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(updated!);
    }

    public async Task<Result<ApprovalDelegationDto>> CreateDelegationAsync(
        Guid delegatorId,
        CreateApprovalDelegationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (delegatorId == Guid.Empty)
        {
            return Result.Failure<ApprovalDelegationDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        ApprovalDelegation delegation;
        try
        {
            delegation = ApprovalDelegation.Create(
                Guid.CreateVersion7(), tenantId, delegatorId, request.DelegateId,
                request.StartsAt, request.EndsAt, request.Scope, now);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ApprovalDelegationDto>(Error.Validation(
                PlatformErrorCodes.ApprovalDelegationInvalid,
                ex.Message));
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.approval_delegations
                (id, tenant_id, delegator_id, delegate_id, starts_at, ends_at, scope, created_at)
            VALUES (@id, @tenantId, @delegatorId, @delegateId, @startsAt, @endsAt, @scope, @createdAt);
            """))
        {
            Add(insert, "id", delegation.Id);
            Add(insert, "tenantId", tenantId);
            Add(insert, "delegatorId", delegation.DelegatorId);
            Add(insert, "delegateId", delegation.DelegateId);
            Add(insert, "startsAt", delegation.StartsAt);
            Add(insert, "endsAt", (object?)delegation.EndsAt ?? DBNull.Value);
            Add(insert, "scope", (object?)delegation.Scope ?? DBNull.Value);
            Add(insert, "createdAt", delegation.CreatedAt);
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await WriteAuditAsync(
            connection, transaction, tenantId, delegatorId, "approval_delegation", delegation.Id,
            "approval.delegation_created", null,
            new { delegation.DelegatorId, delegation.DelegateId, delegation.StartsAt, delegation.EndsAt, delegation.Scope },
            "Approval delegation created", cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDelegationDto(delegation, now));
    }

    public async Task<IReadOnlyList<ApprovalDelegationDto>> ListDelegationsAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return [];
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var items = new List<ApprovalDelegationDto>();
        await using (var command = Command(connection, transaction, """
            SELECT id, tenant_id, delegator_id, delegate_id, starts_at, ends_at, scope,
                   revoked_at, revoked_by, created_at
            FROM platform.approval_delegations
            WHERE tenant_id = @tenantId AND (delegator_id = @actorId OR delegate_id = @actorId)
            ORDER BY created_at DESC, id DESC;
            """))
        {
            Add(command, "tenantId", tenantId);
            Add(command, "actorId", actorId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(ReadDelegation(reader, now));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return items;
    }

    public async Task<Result<ApprovalDelegationDto>> RevokeDelegationAsync(
        Guid delegationId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ApprovalDelegationDto>(Error.Unauthorized(
                PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required."));
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        ApprovalDelegationDto? existing = null;
        await using (var select = Command(connection, transaction, """
            SELECT id, tenant_id, delegator_id, delegate_id, starts_at, ends_at, scope,
                   revoked_at, revoked_by, created_at
            FROM platform.approval_delegations
            WHERE tenant_id = @tenantId AND id = @id
            FOR UPDATE;
            """))
        {
            Add(select, "tenantId", tenantId);
            Add(select, "id", delegationId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                existing = ReadDelegation(reader, now);
            }
        }

        if (existing is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalDelegationDto>(Error.NotFound(
                PlatformErrorCodes.ApprovalDelegationNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalDelegationNotFound)));
        }

        if (existing.DelegatorId != actorId)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalDelegationDto>(Error.Forbidden(
                PlatformErrorCodes.ApprovalNotAllowed,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotAllowed)));
        }

        if (existing.RevokedAt is not null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalDelegationDto>(Error.Conflict(
                PlatformErrorCodes.ApprovalInvalidState,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalInvalidState)));
        }

        await ExecuteAsync(connection, transaction, """
            UPDATE platform.approval_delegations
            SET revoked_at = @now, revoked_by = @actorId
            WHERE tenant_id = @tenantId AND id = @id AND revoked_at IS NULL;
            """, cmd =>
        {
            Add(cmd, "now", now);
            Add(cmd, "actorId", actorId);
            Add(cmd, "tenantId", tenantId);
            Add(cmd, "id", delegationId);
        }, cancellationToken).ConfigureAwait(false);

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, "approval_delegation", delegationId,
            "approval.delegation_revoked",
            new { existing.DelegatorId, existing.DelegateId, existing.Scope },
            new { revokedAt = now, revokedBy = actorId },
            "Approval delegation revoked", cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(existing with { IsActive = false, RevokedAt = now, RevokedBy = actorId });
    }

    public async Task<ApprovalSimulationResponse> SimulateAsync(
        ApprovalSimulationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var policies = await LoadPoliciesAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var delegations = await LoadActiveDelegationsAsync(connection, transaction, tenantId, now, cancellationToken)
            .ConfigureAwait(false);
        var match = ApprovalPolicyMatcher.Match(
            policies,
            new ApprovalMatchInput(
                request.RecordType,
                request.Amount,
                request.Currency,
                request.ProjectId,
                request.Trade,
                request.OnDate ?? DateOnly.FromDateTime(now.UtcDateTime)));

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (match.IsFailure)
        {
            return new ApprovalSimulationResponse(
                null, null, request.Amount, [], match.Error.Message, []);
        }

        var applicableSteps = ApprovalChainRules.SelectApplicableSteps(match.Value.Steps, request.Amount);
        if (applicableSteps.Count == 0)
        {
            return new ApprovalSimulationResponse(
                match.Value.Code, match.Value.Version, request.Amount, [],
                "No approval step applies to this request amount.", []);
        }

        var simulated = new List<ApprovalSimulationStepDto>(applicableSteps.Count);
        var directoryRequest = new CreateApprovalRequestRequest(
            request.RecordType, Guid.Empty, request.ProjectId, request.Amount,
            request.Currency, request.Trade, null, null);
        foreach (var spec in applicableSteps)
        {
            var resolved = await ResolveApproversAsync(tenantId, directoryRequest, spec, cancellationToken)
                .ConfigureAwait(false);
            var direct = resolved.Where(id => id != Guid.Empty).Distinct().ToArray();
            var delegates = delegations
                .Where(d => direct.Contains(d.DelegatorId) && ScopeMatches(d.Scope, request.RecordType))
                .Select(d => d.DelegateId)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToArray();

            simulated.Add(new ApprovalSimulationStepDto(
                spec.Order,
                ApprovalChainRules.NormalizeRuleMode(spec.RuleMode),
                spec.NOf,
                spec.LimitAmount,
                spec.ApproverSource,
                direct,
                delegates,
                spec.TimeoutHours));
        }

        return new ApprovalSimulationResponse(
            match.Value.Code,
            match.Value.Version,
            request.Amount,
            simulated[0].ApproverIds,
            null,
            simulated);
    }

    public async Task<IReadOnlyList<ApprovalPolicyDto>> ListPoliciesAsync(
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var policies = await LoadPoliciesAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return policies
            .OrderBy(p => p.Code, StringComparer.Ordinal)
            .Select(ToPolicyDto)
            .ToArray();
    }

    public async Task<Result<ApprovalPolicyDto>> CreatePolicyAsync(
        CreateApprovalPolicyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.RecordType) ||
            request.Currency.Length != 3 || request.MinAmount < 0 ||
            (request.MaxAmount is { } max && max <= request.MinAmount))
        {
            return Result.Failure<ApprovalPolicyDto>(InvalidState("The approval policy is invalid."));
        }

        if (request.Steps is null || request.Steps.Count == 0)
        {
            return Result.Failure<ApprovalPolicyDto>(InvalidState(
                "An approval policy requires at least one approval step."));
        }

        var specs = new List<ApprovalStepSpec>(request.Steps.Count);
        for (var index = 0; index < request.Steps.Count; index++)
        {
            var step = request.Steps[index];
            if (string.IsNullOrWhiteSpace(step.ApproverSource))
            {
                return Result.Failure<ApprovalPolicyDto>(InvalidState(
                    $"Approval step {index + 1} requires an approver source."));
            }

            if (step.LimitAmount is < 0)
            {
                return Result.Failure<ApprovalPolicyDto>(InvalidState(
                    $"Approval step {index + 1} has an invalid limit amount."));
            }

            if (step.TimeoutHours is <= 0)
            {
                return Result.Failure<ApprovalPolicyDto>(InvalidState(
                    $"Approval step {index + 1} has an invalid timeout."));
            }

            var escalationIds = (step.EscalationApproverIds ?? [])
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToArray();

            var ruleMode = ApprovalChainRules.NormalizeRuleMode(step.RuleMode);
            if (!ApprovalChainRules.IsSupportedRuleMode(ruleMode))
            {
                return Result.Failure<ApprovalPolicyDto>(InvalidState(
                    $"Approval step {index + 1} uses an unsupported rule mode '{step.RuleMode}'."));
            }

            var nOf = ruleMode == ApprovalRuleModes.NOf ? step.NOf : null;
            if (ruleMode == ApprovalRuleModes.NOf && (nOf is null || nOf < 1))
            {
                return Result.Failure<ApprovalPolicyDto>(InvalidState(
                    $"Approval step {index + 1} requires a positive n_of value."));
            }

            specs.Add(new ApprovalStepSpec(
                index + 1, step.ApproverSource, step.ApproverIds ?? [], step.LimitAmount, ruleMode, nOf,
                step.TimeoutHours, escalationIds.Length == 0 ? null : escalationIds));
        }

        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var existing = await LoadPoliciesAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var policyId = Guid.CreateVersion7();

        var candidate = new ApprovalPolicyCandidate(
            policyId,
            request.Code,
            request.RecordType,
            request.MinAmount,
            request.MaxAmount,
            request.Currency.ToUpperInvariant(),
            request.ProjectId,
            request.Trade,
            request.Priority,
            request.IsActive,
            request.EffectiveFrom,
            request.EffectiveTo,
            1,
            specs.ToArray());

        var overlap = ApprovalPolicyMatcher.ValidateNoOverlap(existing, candidate);
        if (overlap is not null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ApprovalPolicyDto>(overlap);
        }

        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.approval_policies
                (id, tenant_id, code, record_type, min_amount, max_amount, currency,
                 project_id, trade, priority, is_active, effective_from, effective_to, version)
            VALUES
                (@id, @tenantId, @code, @recordType, @min, @max, @currency,
                 @projectId, @trade, @priority, @isActive, @from, @to, 1);
            """))
        {
            Add(insert, "id", policyId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "code", request.Code);
            Add(insert, "recordType", request.RecordType);
            Add(insert, "min", request.MinAmount);
            Add(insert, "max", (object?)request.MaxAmount ?? DBNull.Value);
            Add(insert, "currency", request.Currency.ToUpperInvariant());
            Add(insert, "projectId", (object?)request.ProjectId ?? DBNull.Value);
            Add(insert, "trade", (object?)request.Trade ?? DBNull.Value);
            Add(insert, "priority", request.Priority);
            Add(insert, "isActive", request.IsActive);
            Add(insert, "from", request.EffectiveFrom);
            Add(insert, "to", (object?)request.EffectiveTo ?? DBNull.Value);
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var step in candidate.Steps)
        {
            await using var insertStep = Command(connection, transaction, """
                INSERT INTO platform.approval_policy_steps
                    (id, tenant_id, policy_id, step_order, approver_source, approver_ids, limit_amount,
                     rule_mode, n_of, timeout_hours, escalation_approver_ids)
                VALUES (@id, @tenantId, @policyId, @order, @source, @approvers, @limit, @ruleMode, @nOf,
                        @timeoutHours, @escalationApprovers);
                """);
            Add(insertStep, "id", Guid.CreateVersion7());
            Add(insertStep, "tenantId", tenantId);
            Add(insertStep, "policyId", policyId);
            Add(insertStep, "order", step.Order);
            Add(insertStep, "source", step.ApproverSource);
            AddApprovers(insertStep, step.ApproverIds.ToArray());
            Add(insertStep, "limit", (object?)step.LimitAmount ?? DBNull.Value);
            Add(insertStep, "ruleMode", step.RuleMode);
            Add(insertStep, "nOf", (object?)step.NOf ?? DBNull.Value);
            Add(insertStep, "timeoutHours", (object?)step.TimeoutHours ?? DBNull.Value);
            AddNullableApprovers(insertStep, "escalationApprovers", step.EscalationApproverIds?.ToArray());
            await insertStep.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToPolicyDto(candidate));
    }

    private async Task<Guid[]> ResolveApproversAsync(
        Guid tenantId,
        CreateApprovalRequestRequest request,
        ApprovalStepSpec step,
        CancellationToken cancellationToken)
    {
        var resolved = await _directory.ResolveAsync(
            new ApprovalResolutionRequest(
                tenantId,
                request.RecordType,
                request.RecordId,
                request.ProjectId,
                request.Amount,
                request.Currency,
                [step.ApproverSource]),
            cancellationToken).ConfigureAwait(false);

        var ids = resolved.Where(c => c.IsActive).Select(c => c.UserId).ToArray();
        return ids.Length > 0 ? ids : step.ApproverIds.ToArray();
    }

    private static Error? ValidateRequest(CreateApprovalRequestRequest request, Guid actorId)
    {
        if (actorId == Guid.Empty)
        {
            return Error.Unauthorized(PlatformErrorCodes.ApprovalNotApprover, "An authenticated user is required.");
        }

        if (string.IsNullOrWhiteSpace(request.RecordType) || request.RecordId == Guid.Empty)
        {
            return InvalidState("recordType and recordId are required.");
        }

        if (request.Amount <= 0)
        {
            return InvalidState("The request amount must be positive.");
        }

        if (request.Currency.Length != 3)
        {
            return InvalidState("The currency must be a three-letter code.");
        }

        return null;
    }

    /// <summary>
    /// Writes the integration event into <c>platform.outbox</c> on the decision transaction, so the
    /// state change and its event commit together (BR-PLT-60). Consumers deserialize the payload with
    /// their registered event type.
    /// </summary>
    private async Task PublishAsync(
        DbConnection connection,
        DbTransaction transaction,
        string eventType,
        Guid instanceId,
        Guid tenantId,
        CreateApprovalRequestRequest request,
        Guid actorId,
        string status,
        IReadOnlyList<Guid> approverIds,
        Guid requesterId,
        CancellationToken cancellationToken,
        string? decisionComment = null)
    {
        var recordNumber = string.IsNullOrWhiteSpace(request.RecordNumber)
            ? request.RecordId.ToString()
            : request.RecordNumber.Trim();

        object payload = eventType is ApprovalOutcomeEvent.ApprovedEventType
            or ApprovalOutcomeEvent.RejectedEventType
            or ApprovalOutcomeEvent.ReturnedEventType
            or ApprovalOutcomeEvent.CancelledEventType
            ? new ApprovalOutcomeEvent(
                instanceId, request.RecordType, request.RecordId, status,
                request.Amount, request.Currency.ToUpperInvariant(), decisionComment,
                recordNumber, requesterId == Guid.Empty ? null : requesterId)
            : ApprovalRequestedEventV1.Create(
                instanceId, request.RecordType, request.RecordId, recordNumber, status,
                request.Amount, request.Currency, approverIds, requesterId);

        var occurredAt = _clock.GetUtcNow();
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.outbox
                (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                 occurred_at, attempts, next_attempt_at, correlation_id, causation_id, actor_id, project_id)
            VALUES
                (@id, @tenantId, 'approval_instance', @aggregateId, 1, @type, @payload::jsonb,
                 @occurredAt, 0, @occurredAt, @correlationId, NULL, @actorId, @projectId);
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "aggregateId", instanceId);
        Add(command, "type", eventType);
        Add(command, "payload", JsonSerializer.Serialize(payload, _json));
        Add(command, "occurredAt", occurredAt);
        Add(command, "correlationId", Guid.CreateVersion7());
        Add(command, "actorId", actorId);
        Add(command, "projectId", (object?)request.ProjectId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<ApprovalInstanceDto?> LoadInstanceAsync(
        DbConnection connection,
        DbTransaction? transaction,
        Guid instanceId,
        bool forUpdate = false,
        CancellationToken cancellationToken = default)
    {
        var sql = """
            SELECT i.id, i.record_type, i.record_id, i.project_id, i.amount, i.currency,
                   i.status, i.requester_id, i.policy_code, i.policy_version, i.row_version,
                   i.requested_at, i.record_number, i.current_step, s.approver_ids, s.status
            FROM platform.approval_instances i
            LEFT JOIN platform.approval_steps s ON s.instance_id = i.id AND s.step_order = i.current_step
            WHERE i.id = @id
            """;
        sql += forUpdate ? " FOR UPDATE OF i;" : ";";

        await using var command = Command(connection, transaction, sql);
        Add(command, "id", instanceId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new ApprovalInstanceDto(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetGuid(2),
            reader.IsDBNull(3) ? null : reader.GetGuid(3),
            reader.GetDecimal(4),
            reader.GetString(5).Trim(),
            reader.GetString(6),
            reader.GetGuid(7),
            reader.GetString(8),
            reader.GetInt32(9),
            reader.GetInt32(10),
            reader.GetFieldValue<DateTimeOffset>(11),
            reader.IsDBNull(14) ? [] : reader.GetFieldValue<Guid[]>(14),
            reader.IsDBNull(15) ? null : reader.GetString(15),
            reader.GetInt32(13),
            reader.IsDBNull(12) ? null : reader.GetString(12));
    }

    private static async Task<ActiveStepRow?> LoadActiveStepAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid instanceId,
        int currentStep,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT id, step_order, status, rule_mode, n_of, approver_ids
            FROM platform.approval_steps
            WHERE tenant_id = @tenantId AND instance_id = @instanceId AND step_order = @stepOrder
            FOR UPDATE;
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "instanceId", instanceId);
        Add(command, "stepOrder", currentStep);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new ActiveStepRow(
            reader.GetGuid(0),
            reader.GetInt32(1),
            reader.GetString(2),
            ApprovalChainRules.NormalizeRuleMode(reader.GetString(3)),
            reader.IsDBNull(4) ? null : reader.GetInt32(4),
            reader.IsDBNull(5) ? [] : reader.GetFieldValue<Guid[]>(5));
    }

    private static async Task<NextStepRow?> LoadNextWaitingStepAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid instanceId,
        int currentStep,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT id, step_order, approver_ids
            FROM platform.approval_steps
            WHERE tenant_id = @tenantId AND instance_id = @instanceId
              AND step_order > @currentStep AND status = 'waiting'
            ORDER BY step_order ASC
            LIMIT 1
            FOR UPDATE;
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "instanceId", instanceId);
        Add(command, "currentStep", currentStep);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new NextStepRow(
            reader.GetGuid(0),
            reader.GetInt32(1),
            reader.IsDBNull(2) ? [] : reader.GetFieldValue<Guid[]>(2));
    }

    private static async Task<bool> HasVotedAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid stepId,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT 1 FROM platform.approval_decisions
            WHERE tenant_id = @tenantId AND step_id = @stepId AND actor_id = @actorId
              AND action IN ('approve', 'reject')
            LIMIT 1;
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "stepId", stepId);
        Add(command, "actorId", actorId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private static async Task<int> CountStepApprovalsAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid stepId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT COUNT(DISTINCT actor_id) FROM platform.approval_decisions
            WHERE tenant_id = @tenantId AND step_id = @stepId AND action = 'approve';
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "stepId", stepId);
        var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task<int> ExecuteAsync(
        DbConnection connection,
        DbTransaction transaction,
        string sql,
        Action<DbCommand> bind,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, sql);
        bind(command);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<ApprovalPolicyCandidate>> LoadPoliciesAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var steps = new Dictionary<Guid, List<ApprovalStepSpec>>();

        await using (var stepCommand = Command(connection, transaction, """
            SELECT policy_id, step_order, approver_source, approver_ids, limit_amount, rule_mode, n_of,
                   timeout_hours, escalation_approver_ids
            FROM platform.approval_policy_steps
            WHERE tenant_id = @tenantId
            ORDER BY policy_id, step_order;
            """))
        {
            Add(stepCommand, "tenantId", tenantId);
            await using var reader = await stepCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var policyId = reader.GetGuid(0);
                if (!steps.TryGetValue(policyId, out var list))
                {
                    list = [];
                    steps[policyId] = list;
                }

                var ruleMode = ApprovalChainRules.NormalizeRuleMode(reader.GetString(5));
                list.Add(new ApprovalStepSpec(
                    reader.GetInt32(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? [] : reader.GetFieldValue<Guid[]>(3),
                    reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                    ruleMode,
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.IsDBNull(7) ? null : reader.GetInt32(7),
                    reader.IsDBNull(8) ? null : reader.GetFieldValue<Guid[]>(8)));
            }
        }

        var policies = new List<ApprovalPolicyCandidate>();
        await using (var command = Command(connection, transaction, """
            SELECT id, code, record_type, min_amount, max_amount, currency, project_id, trade,
                   priority, is_active, effective_from, effective_to, version
            FROM platform.approval_policies
            WHERE tenant_id = @tenantId;
            """))
        {
            Add(command, "tenantId", tenantId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var id = reader.GetGuid(0);
                policies.Add(new ApprovalPolicyCandidate(
                    id,
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetDecimal(3),
                    reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetGuid(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.GetInt32(8),
                    reader.GetBoolean(9),
                    DateOnly.FromDateTime(reader.GetFieldValue<DateTime>(10)),
                    reader.IsDBNull(11) ? null : DateOnly.FromDateTime(reader.GetFieldValue<DateTime>(11)),
                    reader.GetInt32(12),
                    steps.TryGetValue(id, out var list) ? list : []));
            }
        }

        return policies;
    }

    private static ApprovalPolicyDto ToPolicyDto(ApprovalPolicyCandidate policy) => new(
        policy.Id,
        policy.Code,
        policy.RecordType,
        policy.MinAmount,
        policy.MaxAmount,
        policy.Currency,
        policy.ProjectId,
        policy.Trade,
        policy.Priority,
        policy.IsActive,
        policy.EffectiveFrom,
        policy.EffectiveTo,
        policy.Version,
        policy.Steps
            .OrderBy(s => s.Order)
            .Select(s => new ApprovalStepDto(
                s.Order,
                s.ApproverSource,
                s.ApproverIds,
                s.LimitAmount,
                ApprovalChainRules.NormalizeRuleMode(s.RuleMode),
                s.NOf,
                s.TimeoutHours,
                s.EscalationApproverIds))
            .ToArray());

    private static async Task<bool> IsEligibleActorAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid actorId,
        Guid[] approvers,
        string recordType,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (approvers.Contains(actorId))
        {
            return true;
        }

        return await FindActiveDelegatorAsync(
            connection, transaction, tenantId, actorId, approvers, recordType, now, cancellationToken)
            .ConfigureAwait(false) is not null;
    }

    private static async Task<Guid?> FindActiveDelegatorAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid actorId,
        Guid[] approvers,
        string recordType,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT delegator_id
            FROM platform.approval_delegations
            WHERE tenant_id = @tenantId
              AND delegate_id = @actorId
              AND revoked_at IS NULL
              AND starts_at <= @now
              AND (ends_at IS NULL OR ends_at >= @now)
              AND (scope IS NULL
                   OR lower(scope) = lower(@recordType)
                   OR lower(@recordType) LIKE lower(scope) || '.%'
                   OR lower(split_part(@recordType, '.', 1)) = lower(scope))
              AND delegator_id = ANY(@approvers)
            ORDER BY created_at ASC, id ASC
            LIMIT 1;
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "actorId", actorId);
        Add(command, "now", now);
        Add(command, "recordType", recordType);
        AddApprovers(command, approvers);
        var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return scalar is Guid delegatorId ? delegatorId : null;
    }

    private static async Task<int> CountStepVotesAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid stepId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT COUNT(*) FROM platform.approval_decisions
            WHERE tenant_id = @tenantId AND step_id = @stepId
              AND action IN ('approve', 'reject', 'return', 'cancel');
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "stepId", stepId);
        var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task<IReadOnlyList<DelegationLink>> LoadActiveDelegationsAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var links = new List<DelegationLink>();
        await using var command = Command(connection, transaction, """
            SELECT delegator_id, delegate_id, scope
            FROM platform.approval_delegations
            WHERE tenant_id = @tenantId
              AND revoked_at IS NULL
              AND starts_at <= @now
              AND (ends_at IS NULL OR ends_at >= @now);
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "now", now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            links.Add(new DelegationLink(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return links;
    }

    private static bool ScopeMatches(string? scope, string recordType)
    {
        if (string.IsNullOrWhiteSpace(scope))
        {
            return true;
        }

        var normalizedScope = scope.Trim().ToLowerInvariant();
        var normalizedType = recordType.Trim().ToLowerInvariant();
        return normalizedType == normalizedScope
            || normalizedType.StartsWith(normalizedScope + ".", StringComparison.Ordinal)
            || normalizedType.Split('.')[0] == normalizedScope;
    }

    private static Error? ValidateActionReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Error.Validation(
                PlatformErrorCodes.ApprovalActionReasonRequired,
                PlatformErrorCodes.English(PlatformErrorCodes.ApprovalActionReasonRequired));
        }

        if (reason.Length > MaxCommentLength)
        {
            return Error.Validation(
                PlatformErrorCodes.ApprovalActionReasonRequired,
                "The reason is too long.");
        }

        return null;
    }

    private static ApprovalDelegationDto ReadDelegation(DbDataReader reader, DateTimeOffset now)
    {
        var startsAt = reader.GetFieldValue<DateTimeOffset>(4);
        var endsAt = reader.IsDBNull(5) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(5);
        var revokedAt = reader.IsDBNull(7) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(7);
        var isActive = revokedAt is null && now >= startsAt && (endsAt is null || now <= endsAt.Value);
        return new ApprovalDelegationDto(
            reader.GetGuid(0),
            reader.GetGuid(2),
            reader.GetGuid(3),
            startsAt,
            endsAt,
            reader.IsDBNull(6) ? null : reader.GetString(6),
            isActive,
            revokedAt,
            reader.IsDBNull(8) ? null : reader.GetGuid(8),
            reader.GetFieldValue<DateTimeOffset>(9));
    }

    private static ApprovalDelegationDto ToDelegationDto(ApprovalDelegation delegation, DateTimeOffset now) =>
        new(
            delegation.Id,
            delegation.DelegatorId,
            delegation.DelegateId,
            delegation.StartsAt,
            delegation.EndsAt,
            delegation.Scope,
            delegation.IsActiveAt(now),
            delegation.RevokedAt,
            delegation.RevokedBy,
            delegation.CreatedAt);

    private async Task WriteAuditAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid actorId,
        string entityType,
        Guid entityId,
        string action,
        object? before,
        object? after,
        string? reason,
        CancellationToken cancellationToken)
    {
        if (_auditLog is null)
        {
            return;
        }

        await _auditLog.WriteAsync(
            connection,
            transaction,
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId == Guid.Empty ? null : actorId,
                EntityType: entityType,
                EntityId: entityId,
                Action: action,
                Before: before is null ? null : JsonSerializer.Serialize(before, _json),
                After: after is null ? null : JsonSerializer.Serialize(after, _json),
                Reason: reason,
                ModuleCode: "platform"),
            cancellationToken).ConfigureAwait(false);
    }

    private static Error InvalidStateConflict() =>
        Error.Conflict(
            PlatformErrorCodes.ApprovalInvalidState,
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalInvalidState));

    private static Error InvalidStateValidation(string message) =>
        Error.Validation(
            PlatformErrorCodes.ApprovalInvalidState,
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalInvalidState) + " " + message);

    private static CreateApprovalRequestRequest RequestSnapshot(ApprovalInstanceDto instance) => new(
        instance.RecordType,
        instance.RecordId,
        instance.ProjectId,
        instance.Amount,
        instance.Currency,
        Trade: null,
        Context: null,
        RecordVersion: null,
        RecordNumber: instance.RecordNumber);

    private static Error InvalidState(string message) =>
        Error.Validation(PlatformErrorCodes.ApprovalInvalidState, message);

    private static Error NotFound() =>
        Error.NotFound(PlatformErrorCodes.ApprovalNotFound, PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotFound));

    private static Error AlreadyDecided() =>
        Error.Conflict(PlatformErrorCodes.ApprovalAlreadyDecided, PlatformErrorCodes.English(PlatformErrorCodes.ApprovalAlreadyDecided));

    private static Error SelfApprovalDenied() =>
        Error.Forbidden(PlatformErrorCodes.ApprovalSelfApprovalDenied, PlatformErrorCodes.English(PlatformErrorCodes.ApprovalSelfApprovalDenied));

    private static Error DuplicateVote() =>
        Error.Conflict(PlatformErrorCodes.ApprovalDuplicateVote, PlatformErrorCodes.English(PlatformErrorCodes.ApprovalDuplicateVote));

    private Guid CurrentTenant()
    {
        if (!_tenantContext.HasTenant)
        {
            throw new InvalidOperationException("A tenant context is required.");
        }

        return _tenantContext.Current.Value;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
        command.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static DbCommand Command(
        DbConnection connection,
        DbTransaction? transaction,
        string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static void Add(DbCommand command, string name, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, value));

    private static void AddApprovers(DbCommand command, Guid[] approvers)
    {
        var parameter = new NpgsqlParameter("approvers", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
        {
            Value = approvers
        };
        command.Parameters.Add(parameter);
    }

    private static void AddNullableApprovers(DbCommand command, string name, Guid[]? approvers)
    {
        var parameter = new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid)
        {
            Value = approvers is null ? DBNull.Value : approvers
        };
        command.Parameters.Add(parameter);
    }
}
