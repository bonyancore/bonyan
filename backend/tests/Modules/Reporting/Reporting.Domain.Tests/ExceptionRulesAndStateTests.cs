using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Reporting.Contracts;
using Construction.Reporting.Core.Domain;
using Xunit;

namespace Construction.Reporting.Domain.Tests;

public sealed class ExceptionRulesAndStateTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 13);

    [Fact]
    public void Open_exception_supports_acknowledge_snooze_dismiss_and_resolve()
    {
        var ack = NewOpen();
        Assert.True(ack.Acknowledge(ActorId, Now).IsSuccess);
        Assert.Equal(ExceptionStates.Acknowledged, ack.State);
        Assert.Equal(ActorId, ack.AcknowledgedBy);
        Assert.Equal(2, ack.RowVersion);

        var snoozed = NewOpen();
        Assert.True(snoozed.Snooze(Today.AddDays(3), "awaiting shipment", Today).IsSuccess);
        Assert.Equal(ExceptionStates.Snoozed, snoozed.State);
        Assert.Equal(Today.AddDays(3), snoozed.SnoozedUntil);

        var dismissed = NewOpen();
        Assert.True(dismissed.Dismiss(ActorId, "false positive").IsSuccess);
        Assert.Equal(ExceptionStates.Dismissed, dismissed.State);
        Assert.Equal(ActorId, dismissed.DismissedBy);
        Assert.Equal("false positive", dismissed.DismissedReason);

        var resolved = NewOpen();
        Assert.True(resolved.Resolve(Now).IsSuccess);
        Assert.Equal(ExceptionStates.Resolved, resolved.State);
        Assert.Equal("condition_cleared", resolved.ResolvedReason);
    }

    [Fact]
    public void Acknowledged_allows_snooze_dismiss_resolve_but_rejects_second_acknowledge()
    {
        var exc = NewOpen();
        Assert.True(exc.Acknowledge(ActorId, Now).IsSuccess);

        var duplicateAck = exc.Acknowledge(ActorId, Now);
        Assert.True(duplicateAck.IsFailure);
        Assert.Equal(ErrorType.Conflict, duplicateAck.Error.Type);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, duplicateAck.Error.Code);

        Assert.True(exc.Snooze(Today.AddDays(5), "waiting on vendor", Today).IsSuccess);
        Assert.Equal(ExceptionStates.Snoozed, exc.State);

        var exc2 = NewOpen();
        Assert.True(exc2.Acknowledge(ActorId, Now).IsSuccess);
        Assert.True(exc2.Dismiss(ActorId, "expected variance").IsSuccess);
        Assert.Equal(ExceptionStates.Dismissed, exc2.State);

        var exc3 = NewOpen();
        Assert.True(exc3.Acknowledge(ActorId, Now).IsSuccess);
        Assert.True(exc3.Resolve(Now).IsSuccess);
        Assert.Equal(ExceptionStates.Resolved, exc3.State);
    }

    [Fact]
    public void Snoozed_allows_acknowledge_resnooze_dismiss_resolve_and_wakes_on_expiry_or_severity_rise()
    {
        var exc = NewOpen(ExceptionSeverities.Warning);
        Assert.True(exc.Snooze(Today.AddDays(4), "defer review", Today).IsSuccess);

        Assert.True(exc.Snooze(Today.AddDays(6), "extend snooze", Today).IsSuccess);
        Assert.Equal(Today.AddDays(6), exc.SnoozedUntil);

        // Before until date with same severity -> stays snoozed.
        Assert.True(exc.Observe(ExceptionSeverities.Warning, 100m, Now.AddDays(2), Today.AddDays(2)).IsSuccess);
        Assert.Equal(ExceptionStates.Snoozed, exc.State);

        // Date reached -> wakes back to open.
        Assert.True(exc.Observe(ExceptionSeverities.Warning, 100m, Now.AddDays(6), Today.AddDays(6)).IsSuccess);
        Assert.Equal(ExceptionStates.Open, exc.State);
        Assert.Null(exc.SnoozedUntil);

        // Severity rises from warning to critical -> wakes immediately even before date.
        var escalating = NewOpen(ExceptionSeverities.Warning);
        Assert.True(escalating.Snooze(Today.AddDays(10), "check next week", Today).IsSuccess);
        Assert.True(escalating.Observe(ExceptionSeverities.Critical, 200m, Now.AddDays(1), Today.AddDays(1)).IsSuccess);
        Assert.Equal(ExceptionStates.Open, escalating.State);
        Assert.Equal(ExceptionSeverities.Critical, escalating.Severity);

        // Acknowledge from snoozed clears SnoozedUntil.
        var ackFromSnooze = NewOpen();
        Assert.True(ackFromSnooze.Snooze(Today.AddDays(2), "short snooze", Today).IsSuccess);
        Assert.True(ackFromSnooze.Acknowledge(ActorId, Now).IsSuccess);
        Assert.Equal(ExceptionStates.Acknowledged, ackFromSnooze.State);
        Assert.Null(ackFromSnooze.SnoozedUntil);
    }

    [Fact]
    public void Dismissed_rejects_user_transitions_stays_suppressed_while_active_and_only_resolves_when_cleared()
    {
        var exc = NewOpen();
        Assert.True(exc.Dismiss(ActorId, "accepted by owner").IsSuccess);

        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Acknowledge(ActorId, Now).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Snooze(Today.AddDays(2), "reason", Today).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Dismiss(ActorId, "again").Error.Code);

        // Condition remains active: dismissed stays dismissed (suppressed).
        Assert.True(exc.Observe(ExceptionSeverities.Critical, 500m, Now.AddHours(1), Today).IsSuccess);
        Assert.Equal(ExceptionStates.Dismissed, exc.State);

        // Condition clears: resolves so future recurrence can open a fresh row.
        Assert.True(exc.Resolve(Now.AddDays(1)).IsSuccess);
        Assert.Equal(ExceptionStates.Resolved, exc.State);
    }

    [Fact]
    public void Resolved_is_terminal_and_rejects_every_transition()
    {
        var exc = NewOpen();
        Assert.True(exc.Resolve(Now).IsSuccess);

        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Acknowledge(ActorId, Now).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Snooze(Today.AddDays(2), "reason", Today).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Dismiss(ActorId, "reason").Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Resolve(Now).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionInvalidState, exc.Observe(ExceptionSeverities.Warning, 1m, Now, Today).Error.Code);
    }

    [Fact]
    public void Snooze_and_dismiss_require_reason_and_valid_future_date_within_severity_window()
    {
        var warning = NewOpen(ExceptionSeverities.Warning);
        Assert.Equal(ReportingErrorCodes.ExceptionReasonRequired, warning.Snooze(Today.AddDays(2), "   ", Today).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionReasonRequired, warning.Dismiss(ActorId, null).Error.Code);
        Assert.Equal(ReportingErrorCodes.ExceptionReasonRequired, warning.Dismiss(ActorId, "four").Error.Code);
        Assert.Equal(ReportingErrorCodes.SnoozeDateInvalid, warning.Snooze(Today, "same day", Today).Error.Code);
        Assert.Equal(ReportingErrorCodes.SnoozeDateInvalid, warning.Snooze(Today.AddDays(-1), "past", Today).Error.Code);
        Assert.Equal(ReportingErrorCodes.SnoozeTooLong, warning.Snooze(Today.AddDays(31), "too long", Today).Error.Code);

        var critical = NewOpen(ExceptionSeverities.Critical);
        Assert.Equal(ReportingErrorCodes.SnoozeTooLong, critical.Snooze(Today.AddDays(8), "over 7d", Today).Error.Code);
        Assert.True(critical.Snooze(Today.AddDays(7), "max 7d", Today).IsSuccess);
    }

    [Fact]
    public void Approval_pending_rule_checks_exact_boundaries()
    {
        var id = Guid.NewGuid();
        Assert.Empty(ExceptionRules.Evaluate([], [new ApprovalExceptionFact(id, 100_000m, 2.00m)]));

        var warn = Assert.Single(ExceptionRules.Evaluate([], [new ApprovalExceptionFact(id, 100_000m, 2.01m)]));
        Assert.Equal(ExceptionRuleCodes.ApprovalPending, warn.RuleCode);
        Assert.Equal(ExceptionSeverities.Warning, warn.Severity);
        Assert.Equal(100_000m, warn.MeasureAmount);

        var stillWarn = Assert.Single(ExceptionRules.Evaluate([], [new ApprovalExceptionFact(id, 100_000m, 5.00m)]));
        Assert.Equal(ExceptionSeverities.Warning, stillWarn.Severity);

        var crit = Assert.Single(ExceptionRules.Evaluate([], [new ApprovalExceptionFact(id, 100_000m, 5.01m)]));
        Assert.Equal(ExceptionSeverities.Critical, crit.Severity);
    }

    [Fact]
    public void Budget_used_progress_low_rule_checks_boundaries_and_skips_nulls()
    {
        var wp = Guid.NewGuid();

        // Exact 0.90 usage or exact 0.70 actual progress does not fire.
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 900m, 0.50m, null, null, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 910m, 0.70m, null, null, null)], []));

        // Nulls skip rather than counting as zero.
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 950m, null, null, null, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 0.20m, null, null, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, null, 950m, 0.20m, null, null, null)], []));

        var fired = Assert.Single(ExceptionRules.Evaluate(
            [new TradeExceptionFact(wp, 1000m, 901m, 0.69m, null, null, null)], []));
        Assert.Equal(ExceptionRuleCodes.BudgetUsedProgressLow, fired.RuleCode);
        Assert.Equal(ExceptionSeverities.Warning, fired.Severity);
        Assert.Equal(901m, fired.MeasureAmount);
    }

    [Fact]
    public void Trade_cpi_low_and_spi_low_and_over_budget_check_boundaries_and_skip_nulls()
    {
        var wp = Guid.NewGuid();

        // CPI: requires actual >= 0.10, warning < 0.90, critical < 0.80.
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 500m, 0.09m, 0.50m, null, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 500m, 0.10m, 0.90m, null, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 500m, 0.50m, null, null, null)], []));

        var cpiWarn = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 500m, 0.10m, 0.80m, null, null)], []));
        Assert.Equal(ExceptionSeverities.Warning, cpiWarn.Severity);

        var cpiCrit = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, 500m, 0.25m, 0.7999m, null, null)], []));
        Assert.Equal(ExceptionSeverities.Critical, cpiCrit.Severity);

        // SPI: warning < 0.85, critical < 0.70, skipped if null or trade complete (actual >= 1.0).
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 0.50m, null, 0.85m, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 1.00m, null, 0.50m, null)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 0.50m, null, null, null)], []));

        var spiWarn = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 0.40m, null, 0.70m, null)], []));
        Assert.Equal(ExceptionSeverities.Warning, spiWarn.Severity);

        var spiCrit = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1000m, null, 0.40m, null, 0.6999m, null)], []));
        Assert.Equal(ExceptionSeverities.Critical, spiCrit.Severity);

        // Over budget: warning > budget * 1.05, critical > budget * 1.15.
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1_000_000m, null, 0.40m, null, null, 1_050_000m)], []));
        Assert.Empty(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1_000_000m, null, 0.40m, null, null, null)], []));

        var eacWarn = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1_000_000m, null, 0.40m, null, null, 1_150_000m)], []));
        Assert.Equal(ExceptionSeverities.Warning, eacWarn.Severity);
        Assert.Equal(150_000m, eacWarn.MeasureAmount);

        var eacCrit = Assert.Single(ExceptionRules.Evaluate([new TradeExceptionFact(wp, 1_000_000m, null, 0.40m, null, null, 1_150_001m)], []));
        Assert.Equal(ExceptionSeverities.Critical, eacCrit.Severity);
    }

    [Fact]
    public void Project_override_beats_tenant_rule_and_feeds_trade_status_thresholds()
    {
        var tenantRules = new[]
        {
            new TenantRuleConfig(ExceptionRuleCodes.TradeSpiLow, true, 0.80m, 0.65m)
        };
        var projectOverrides = new[]
        {
            new ProjectRuleOverrideConfig(ExceptionRuleCodes.TradeSpiLow, null, 0.90m, null, "tight schedule")
        };

        var tenantOnly = ExceptionRules.Resolve(tenantRules);
        var withProject = ExceptionRules.Resolve(tenantRules, projectOverrides);

        Assert.Equal(0.80m, tenantOnly[ExceptionRuleCodes.TradeSpiLow].Threshold1);
        Assert.Equal(0.90m, withProject[ExceptionRuleCodes.TradeSpiLow].Threshold1);
        // Null Threshold2 in project override inherits 0.65 from tenant rule.
        Assert.Equal(0.65m, withProject[ExceptionRuleCodes.TradeSpiLow].Threshold2);

        var wp = Guid.NewGuid();
        var fact = new TradeExceptionFact(wp, 1_000_000m, null, 0.50m, null, 0.85m, null);

        // SPI 0.85 is fine under tenant rule (0.80) and triggers under project override (0.90).
        Assert.Empty(ExceptionRules.Evaluate([fact], [], tenantOnly));
        Assert.Single(ExceptionRules.Evaluate([fact], [], withProject));

        // TradeStatusClassifier obeys the same override chain (TS-RPT-14 / Plan §19).
        Assert.NotEqual("late", TradeStatusClassifier.Classify(1_000_000m, 0.50m, 1.0m, 0.85m, ExceptionRules.ToStatusThresholds(tenantOnly)).Status);
        Assert.Equal("late", TradeStatusClassifier.Classify(1_000_000m, 0.50m, 1.0m, 0.85m, ExceptionRules.ToStatusThresholds(withProject)).Status);
    }

    private static ReportingException NewOpen(string severity = ExceptionSeverities.Warning) =>
        ReportingException.CreateOpen(
            Tenant,
            ProjectId,
            new ExceptionCandidate(
                ExceptionRules.Key(ExceptionRuleCodes.TradeSpiLow, Guid.NewGuid()),
                ExceptionRuleCodes.TradeSpiLow,
                ExceptionCategories.Schedule,
                severity,
                Guid.NewGuid(),
                "work_package",
                Guid.NewGuid(),
                10_000m),
            Now);
}
