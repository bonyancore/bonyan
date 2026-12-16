using Construction.Kernel;
using Construction.Reporting.Contracts;

namespace Construction.Reporting.Core.Domain;

public static class ExceptionRuleCodes
{
    public const string ApprovalPending = "approval_pending";
    public const string BudgetUsedProgressLow = "budget_used_progress_low";
    public const string TradeCpiLow = "trade_cpi_low";
    public const string TradeSpiLow = "trade_spi_low";
    public const string TradeOverBudget = "trade_over_budget";
}

public sealed record ExceptionRuleDefinition(
    string RuleCode,
    string Category,
    string NameAr,
    string NameEn,
    string DefaultSeverity,
    decimal DefaultThreshold1,
    decimal? DefaultThreshold2);

public sealed record TenantRuleConfig(
    string RuleCode,
    bool IsEnabled,
    decimal Threshold1,
    decimal? Threshold2);

public sealed record ProjectRuleOverrideConfig(
    string RuleCode,
    bool? IsEnabled,
    decimal? Threshold1,
    decimal? Threshold2,
    string? Reason);

public sealed record EffectiveExceptionRule(
    string RuleCode,
    string Category,
    string NameAr,
    string NameEn,
    bool IsEnabled,
    decimal Threshold1,
    decimal? Threshold2,
    bool IsOverridden,
    string? OverrideReason);

public sealed record TradeExceptionFact(
    Guid WorkPackageId,
    decimal? Budget,
    decimal? Accrued,
    decimal? ActualFraction,
    decimal? Cpi,
    decimal? Spi,
    decimal? Eac);

public sealed record ApprovalExceptionFact(
    Guid InstanceId,
    decimal Amount,
    decimal WaitingDays);

public sealed record ExceptionCandidate(
    string Key,
    string RuleCode,
    string Category,
    string Severity,
    Guid? WorkPackageId,
    string RefType,
    Guid RefId,
    decimal? MeasureAmount);

/// <summary>
/// Spec 03 §6.2 &amp; BR-RPT-10..12: pure catalog, threshold resolution (project override -&gt; tenant -&gt; code default)
/// and rule evaluation. A null input skips its rule and is never treated as zero.
/// </summary>
public static class ExceptionRules
{
    public const decimal DefaultApprovalOverdueHours = 48m;
    private const decimal MinProgressForCpiRule = 0.10m;
    private const decimal StatusBuffer = 0.05m;

    public static readonly IReadOnlyList<ExceptionRuleDefinition> Catalog =
    [
        new(
            ExceptionRuleCodes.ApprovalPending,
            ExceptionCategories.Approval,
            "طلب موافقة معلق",
            "Approval request pending beyond threshold",
            ExceptionSeverities.Warning,
            2m,
            5m),
        new(
            ExceptionRuleCodes.BudgetUsedProgressLow,
            ExceptionCategories.Cost,
            "استهلاك الميزانية مرتفع مع تقدم منخفض",
            "High budget usage with low progress",
            ExceptionSeverities.Warning,
            0.90m,
            0.70m),
        new(
            ExceptionRuleCodes.TradeCpiLow,
            ExceptionCategories.Cost,
            "انخفاض مؤشر كفاءة التكلفة للبند",
            "Trade cost performance index (CPI) below threshold",
            ExceptionSeverities.Warning,
            0.90m,
            0.80m),
        new(
            ExceptionRuleCodes.TradeSpiLow,
            ExceptionCategories.Schedule,
            "تأخر الجدول الزمني للبند",
            "Trade schedule performance index (SPI) below threshold",
            ExceptionSeverities.Warning,
            0.85m,
            0.70m),
        new(
            ExceptionRuleCodes.TradeOverBudget,
            ExceptionCategories.Cost,
            "التكلفة المتوقعة للبند تتجاوز الميزانية",
            "Trade forecast cost (EAC) exceeds budget threshold",
            ExceptionSeverities.Warning,
            0.05m,
            0.15m)
    ];

    private static readonly Dictionary<string, ExceptionRuleDefinition> ByCode =
        Catalog.ToDictionary(x => x.RuleCode, StringComparer.Ordinal);

    public static bool TryGetDefinition(string ruleCode, out ExceptionRuleDefinition definition) =>
        ByCode.TryGetValue(ruleCode, out definition!);

    public static IReadOnlyDictionary<string, EffectiveExceptionRule> Resolve(
        IEnumerable<TenantRuleConfig>? tenantRules = null,
        IEnumerable<ProjectRuleOverrideConfig>? projectOverrides = null)
    {
        var tenantMap = (tenantRules ?? []).ToDictionary(x => x.RuleCode, StringComparer.Ordinal);
        var projectMap = (projectOverrides ?? []).ToDictionary(x => x.RuleCode, StringComparer.Ordinal);

        var resolved = new Dictionary<string, EffectiveExceptionRule>(Catalog.Count, StringComparer.Ordinal);
        foreach (var def in Catalog)
        {
            tenantMap.TryGetValue(def.RuleCode, out var tenant);
            projectMap.TryGetValue(def.RuleCode, out var project);

            var isEnabled = project?.IsEnabled ?? tenant?.IsEnabled ?? true;
            var t1 = project?.Threshold1 ?? tenant?.Threshold1 ?? def.DefaultThreshold1;
            var t2 = project?.Threshold2 ?? tenant?.Threshold2 ?? def.DefaultThreshold2;
            var isOverridden = project is not null
                && (project.IsEnabled is not null || project.Threshold1 is not null || project.Threshold2 is not null);

            resolved[def.RuleCode] = new EffectiveExceptionRule(
                def.RuleCode,
                def.Category,
                def.NameAr,
                def.NameEn,
                isEnabled,
                t1,
                t2,
                isOverridden,
                isOverridden ? project!.Reason : null);
        }

        return resolved;
    }

    public static Result ValidateEffective(EffectiveExceptionRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (rule.Threshold1 < 0m || rule.Threshold2 is < 0m)
        {
            return Result.Failure(ThresholdInvalid());
        }

        return rule.RuleCode switch
        {
            ExceptionRuleCodes.ApprovalPending or ExceptionRuleCodes.TradeOverBudget
                when rule.Threshold2 is { } t2 && t2 < rule.Threshold1 =>
                Result.Failure(ThresholdInvalid()),

            ExceptionRuleCodes.TradeCpiLow or ExceptionRuleCodes.TradeSpiLow
                when rule.Threshold2 is { } t2 && t2 > rule.Threshold1 =>
                Result.Failure(ThresholdInvalid()),

            ExceptionRuleCodes.BudgetUsedProgressLow
                when rule.Threshold1 > 1m || rule.Threshold2 is > 1m =>
                Result.Failure(ThresholdInvalid()),

            _ => Result.Success()
        };
    }

    /// <summary>
    /// Derives <see cref="StatusThresholds"/> from the resolved <c>trade_spi_low</c> and <c>trade_cpi_low</c>
    /// rules so scorecard status and exception thresholds share one override chain (BR-RPT-04, BR-RPT-12).
    /// </summary>
    public static StatusThresholds ToStatusThresholds(IReadOnlyDictionary<string, EffectiveExceptionRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var spi = rules.GetValueOrDefault(ExceptionRuleCodes.TradeSpiLow);
        var cpi = rules.GetValueOrDefault(ExceptionRuleCodes.TradeCpiLow);

        var lateSpi = spi is { IsEnabled: true } ? spi.Threshold1 : 0m;
        var riskSpi = spi is { IsEnabled: true } ? Math.Min(1m, spi.Threshold1 + StatusBuffer) : 0m;
        var riskCpi = cpi is { IsEnabled: true } ? Math.Min(1m, cpi.Threshold1 + StatusBuffer) : 0m;

        return new StatusThresholds(lateSpi, riskSpi, riskCpi);
    }

    public static decimal ApprovalOverdueHours(IReadOnlyDictionary<string, EffectiveExceptionRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.TryGetValue(ExceptionRuleCodes.ApprovalPending, out var rule)
            ? rule.Threshold1 * 24m
            : DefaultApprovalOverdueHours;
    }

    public static IReadOnlyList<ExceptionCandidate> Evaluate(
        IEnumerable<TradeExceptionFact> trades,
        IEnumerable<ApprovalExceptionFact> approvals,
        IReadOnlyDictionary<string, EffectiveExceptionRule>? effectiveRules = null)
    {
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(approvals);

        var rules = effectiveRules ?? Resolve();
        var candidates = new List<ExceptionCandidate>();

        if (rules.TryGetValue(ExceptionRuleCodes.ApprovalPending, out var approvalRule) && approvalRule.IsEnabled)
        {
            foreach (var approval in approvals)
            {
                if (approval.WaitingDays <= approvalRule.Threshold1)
                {
                    continue;
                }

                var severity = approvalRule.Threshold2 is { } t2 && approval.WaitingDays > t2
                    ? ExceptionSeverities.Critical
                    : ExceptionSeverities.Warning;

                candidates.Add(new ExceptionCandidate(
                    Key(ExceptionRuleCodes.ApprovalPending, approval.InstanceId),
                    ExceptionRuleCodes.ApprovalPending,
                    ExceptionCategories.Approval,
                    severity,
                    WorkPackageId: null,
                    RefType: "approval_instance",
                    RefId: approval.InstanceId,
                    MeasureAmount: approval.Amount));
            }
        }

        foreach (var trade in trades)
        {
            EvaluateBudgetUsedProgressLow(rules, trade, candidates);
            EvaluateTradeCpiLow(rules, trade, candidates);
            EvaluateTradeSpiLow(rules, trade, candidates);
            EvaluateTradeOverBudget(rules, trade, candidates);
        }

        return candidates;
    }

    public static (string TitleAr, string TitleEn) FormatTitles(
        string ruleCode,
        string? tradeCode = null,
        string? tradeNameAr = null)
    {
        if (!ByCode.TryGetValue(ruleCode, out var def))
        {
            return (ruleCode, ruleCode);
        }

        var arSuffix = !string.IsNullOrWhiteSpace(tradeNameAr)
            ? $": {tradeNameAr}"
            : !string.IsNullOrWhiteSpace(tradeCode)
                ? $": {tradeCode}"
                : string.Empty;
        var enSuffix = !string.IsNullOrWhiteSpace(tradeCode) ? $" ({tradeCode})" : string.Empty;

        return (def.NameAr + arSuffix, def.NameEn + enSuffix);
    }

    public static string Key(string ruleCode, Guid refId) => $"{ruleCode}:{refId:D}";

    private static void EvaluateBudgetUsedProgressLow(
        IReadOnlyDictionary<string, EffectiveExceptionRule> rules,
        TradeExceptionFact trade,
        List<ExceptionCandidate> candidates)
    {
        if (!rules.TryGetValue(ExceptionRuleCodes.BudgetUsedProgressLow, out var rule) || !rule.IsEnabled)
        {
            return;
        }

        if (trade.Budget is not > 0m || trade.Accrued is not decimal accrued || trade.ActualFraction is not decimal actual)
        {
            return;
        }

        var maxActual = rule.Threshold2 ?? 0.70m;
        if (accrued / trade.Budget.Value > rule.Threshold1 && actual < maxActual)
        {
            candidates.Add(new ExceptionCandidate(
                Key(ExceptionRuleCodes.BudgetUsedProgressLow, trade.WorkPackageId),
                ExceptionRuleCodes.BudgetUsedProgressLow,
                ExceptionCategories.Cost,
                ExceptionSeverities.Warning,
                trade.WorkPackageId,
                "work_package",
                trade.WorkPackageId,
                accrued));
        }
    }

    private static void EvaluateTradeCpiLow(
        IReadOnlyDictionary<string, EffectiveExceptionRule> rules,
        TradeExceptionFact trade,
        List<ExceptionCandidate> candidates)
    {
        if (!rules.TryGetValue(ExceptionRuleCodes.TradeCpiLow, out var rule) || !rule.IsEnabled)
        {
            return;
        }

        if (trade.Cpi is not decimal cpi || trade.ActualFraction is not decimal actual || actual < MinProgressForCpiRule)
        {
            return;
        }

        if (cpi >= rule.Threshold1)
        {
            return;
        }

        var severity = rule.Threshold2 is { } t2 && cpi < t2
            ? ExceptionSeverities.Critical
            : ExceptionSeverities.Warning;

        candidates.Add(new ExceptionCandidate(
            Key(ExceptionRuleCodes.TradeCpiLow, trade.WorkPackageId),
            ExceptionRuleCodes.TradeCpiLow,
            ExceptionCategories.Cost,
            severity,
            trade.WorkPackageId,
            "work_package",
            trade.WorkPackageId,
            trade.Accrued));
    }

    private static void EvaluateTradeSpiLow(
        IReadOnlyDictionary<string, EffectiveExceptionRule> rules,
        TradeExceptionFact trade,
        List<ExceptionCandidate> candidates)
    {
        if (!rules.TryGetValue(ExceptionRuleCodes.TradeSpiLow, out var rule) || !rule.IsEnabled)
        {
            return;
        }

        if (trade.Spi is not decimal spi || trade.ActualFraction >= 1m || spi >= rule.Threshold1)
        {
            return;
        }

        var severity = rule.Threshold2 is { } t2 && spi < t2
            ? ExceptionSeverities.Critical
            : ExceptionSeverities.Warning;

        candidates.Add(new ExceptionCandidate(
            Key(ExceptionRuleCodes.TradeSpiLow, trade.WorkPackageId),
            ExceptionRuleCodes.TradeSpiLow,
            ExceptionCategories.Schedule,
            severity,
            trade.WorkPackageId,
            "work_package",
            trade.WorkPackageId,
            MeasureAmount: null));
    }

    private static void EvaluateTradeOverBudget(
        IReadOnlyDictionary<string, EffectiveExceptionRule> rules,
        TradeExceptionFact trade,
        List<ExceptionCandidate> candidates)
    {
        if (!rules.TryGetValue(ExceptionRuleCodes.TradeOverBudget, out var rule) || !rule.IsEnabled)
        {
            return;
        }

        if (trade.Budget is not > 0m || trade.Eac is not decimal eac)
        {
            return;
        }

        var budget = trade.Budget.Value;
        if (eac <= budget * (1m + rule.Threshold1))
        {
            return;
        }

        var severity = rule.Threshold2 is { } t2 && eac > budget * (1m + t2)
            ? ExceptionSeverities.Critical
            : ExceptionSeverities.Warning;

        candidates.Add(new ExceptionCandidate(
            Key(ExceptionRuleCodes.TradeOverBudget, trade.WorkPackageId),
            ExceptionRuleCodes.TradeOverBudget,
            ExceptionCategories.Cost,
            severity,
            trade.WorkPackageId,
            "work_package",
            trade.WorkPackageId,
            eac - budget));
    }

    private static Error ThresholdInvalid() =>
        Error.Validation(
            ReportingErrorCodes.ThresholdInvalid,
            ReportingErrorCodes.English(ReportingErrorCodes.ThresholdInvalid));
}
