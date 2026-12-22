using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Reporting.Contracts;

namespace Construction.Reporting.Core.Domain;

public static class ExceptionStates
{
    public const string Open = "open";
    public const string Acknowledged = "acknowledged";
    public const string Snoozed = "snoozed";
    public const string Dismissed = "dismissed";
    public const string Resolved = "resolved";
}

public static class ExceptionSeverities
{
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static int Rank(string severity) => severity switch
    {
        Critical => 3,
        Warning => 2,
        _ => 1
    };
}

public static class ExceptionCategories
{
    public const string Approval = "approval";
    public const string Cost = "cost";
    public const string Schedule = "schedule";
}

/// <summary>
/// Spec 03 §4.7 &amp; §5.2: projection row with user-handled state (acknowledge, snooze, dismiss)
/// reconciled by <c>ExceptionEngine</c>.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "Domain term for a management exception row (Spec 03 §4.7), not a CLR System.Exception.")]
public sealed class ReportingException : ITenantScopedEntity
{
    public const int MaxReasonLength = 2000;
    public const int MinDismissReasonLength = 5;
    public const int MaxSnoozeDays = 30;
    public const int MaxCriticalSnoozeDays = 7;

    private ReportingException()
    {
        ExceptionKey = string.Empty;
        RuleCode = string.Empty;
        Category = string.Empty;
        Severity = string.Empty;
        State = string.Empty;
        RefType = string.Empty;
    }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string ExceptionKey { get; private set; }
    public string RuleCode { get; private set; }
    public string Category { get; private set; }
    public string Severity { get; private set; }
    public string State { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public string RefType { get; private set; }
    public Guid RefId { get; private set; }
    public decimal? MeasureAmount { get; private set; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public string? ResolvedReason { get; private set; }
    public Guid? AcknowledgedBy { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public DateOnly? SnoozedUntil { get; private set; }
    public Guid? DismissedBy { get; private set; }
    public string? DismissedReason { get; private set; }
    public Guid? OwnerId { get; private set; }
    public string? Explanation { get; private set; }
    public DateTimeOffset? DueAt { get; private set; }
    public int RowVersion { get; private set; }

    public static ReportingException CreateOpen(
        TenantId tenantId,
        Guid projectId,
        ExceptionCandidate candidate,
        DateTimeOffset seenAt)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        tenantId.EnsureValid();

        return new ReportingException
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ExceptionKey = candidate.Key,
            RuleCode = candidate.RuleCode,
            Category = candidate.Category,
            Severity = candidate.Severity,
            State = ExceptionStates.Open,
            ProjectId = projectId,
            WorkPackageId = candidate.WorkPackageId,
            RefType = candidate.RefType,
            RefId = candidate.RefId,
            MeasureAmount = candidate.MeasureAmount,
            FirstSeenAt = seenAt,
            LastSeenAt = seenAt,
            DueAt = seenAt.AddDays(
                string.Equals(candidate.Severity, ExceptionSeverities.Critical, StringComparison.Ordinal) ? 7 : 30),
            RowVersion = 1
        };
    }

    public Result Acknowledge(Guid actorId, DateTimeOffset at)
    {
        if (State is not (ExceptionStates.Open or ExceptionStates.Snoozed))
        {
            return Result.Failure(InvalidState());
        }

        State = ExceptionStates.Acknowledged;
        AcknowledgedBy = actorId;
        AcknowledgedAt = at;
        SnoozedUntil = null;
        RowVersion++;
        return Result.Success();
    }

    public Result Snooze(DateOnly until, string? reason, DateOnly today)
    {
        if (State is not (ExceptionStates.Open or ExceptionStates.Acknowledged or ExceptionStates.Snoozed))
        {
            return Result.Failure(InvalidState());
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxReasonLength)
        {
            return Result.Failure(ReasonRequired());
        }

        if (until <= today)
        {
            return Result.Failure(Error.Validation(
                ReportingErrorCodes.SnoozeDateInvalid,
                ReportingErrorCodes.English(ReportingErrorCodes.SnoozeDateInvalid)));
        }

        var maxDays = string.Equals(Severity, ExceptionSeverities.Critical, StringComparison.Ordinal)
            ? MaxCriticalSnoozeDays
            : MaxSnoozeDays;
        if (until > today.AddDays(maxDays))
        {
            return Result.Failure(Error.Validation(
                ReportingErrorCodes.SnoozeTooLong,
                ReportingErrorCodes.English(ReportingErrorCodes.SnoozeTooLong)));
        }

        State = ExceptionStates.Snoozed;
        SnoozedUntil = until;
        RowVersion++;
        return Result.Success();
    }

    public Result Dismiss(Guid actorId, string? reason)
    {
        if (State is not (ExceptionStates.Open or ExceptionStates.Acknowledged or ExceptionStates.Snoozed))
        {
            return Result.Failure(InvalidState());
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < MinDismissReasonLength || reason.Trim().Length > MaxReasonLength)
        {
            return Result.Failure(ReasonRequired());
        }

        State = ExceptionStates.Dismissed;
        DismissedBy = actorId;
        DismissedReason = reason.Trim();
        SnoozedUntil = null;
        RowVersion++;
        return Result.Success();
    }

    /// <summary>
    /// Engine reconciliation when the condition is still active. Refreshes <c>LastSeenAt</c>,
    /// <c>MeasureAmount</c> and <c>Severity</c>, and wakes a snoozed row when its date has arrived
    /// or its severity rose (Spec 03 §5.2). Dismissed rows stay suppressed until the condition clears.
    /// </summary>
    public Result Observe(string severity, decimal? measureAmount, DateTimeOffset seenAt, DateOnly today)
    {
        if (State == ExceptionStates.Resolved)
        {
            return Result.Failure(InvalidState());
        }

        var severityRose = ExceptionSeverities.Rank(severity) > ExceptionSeverities.Rank(Severity);
        LastSeenAt = seenAt;
        MeasureAmount = measureAmount;
        Severity = severity;

        if (State == ExceptionStates.Snoozed
            && ((SnoozedUntil is { } until && today >= until) || severityRose))
        {
            State = ExceptionStates.Open;
            SnoozedUntil = null;
            RowVersion++;
        }

        return Result.Success();
    }

    public Result Resolve(DateTimeOffset resolvedAt, string reason = "condition_cleared")
    {
        if (State == ExceptionStates.Resolved)
        {
            return Result.Failure(InvalidState());
        }

        State = ExceptionStates.Resolved;
        ResolvedAt = resolvedAt;
        ResolvedReason = string.IsNullOrWhiteSpace(reason) ? "condition_cleared" : reason.Trim();
        SnoozedUntil = null;
        RowVersion++;
        return Result.Success();
    }

    private static Error InvalidState() =>
        Error.Conflict(
            ReportingErrorCodes.ExceptionInvalidState,
            ReportingErrorCodes.English(ReportingErrorCodes.ExceptionInvalidState));

    private static Error ReasonRequired() =>
        Error.Validation(
            ReportingErrorCodes.ExceptionReasonRequired,
            ReportingErrorCodes.English(ReportingErrorCodes.ExceptionReasonRequired));
}
