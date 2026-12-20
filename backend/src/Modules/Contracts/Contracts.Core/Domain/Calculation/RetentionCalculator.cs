namespace Construction.Contracts.Core.Domain.Calculation;

public sealed record RetentionLedgerTotals(
    decimal TotalHeld,
    decimal TotalReleased,
    decimal CurrentBalance);

public sealed record RetentionGateEvaluation(
    bool GateMet,
    string? MissingReason,
    int? OpenCriticalPunch,
    DateOnly? HandoverCompletedOn,
    DateOnly? DlpEligibleOn,
    Guid? HandoverPackageId);

/// <summary>
/// Pure domain calculator for retention ledger balances, stage releasable amounts,
/// and closeout gate checks (Spec 09 §6.4 BR-CON-19, §15.1 G7).
/// </summary>
public static class RetentionCalculator
{
    public static RetentionLedgerTotals ComputeLedgerTotals(IEnumerable<RetentionLedgerEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var entryList = entries as IReadOnlyList<RetentionLedgerEntry> ?? entries.ToList();
        var byId = entryList.ToDictionary(e => e.Id);

        decimal held = 0m;
        decimal released = 0m;

        foreach (var entry in entryList)
        {
            switch (entry.EntryType)
            {
                case RetentionLedgerEntryType.Held:
                    held += entry.Amount;
                    break;
                case RetentionLedgerEntryType.Released:
                    released += entry.Amount;
                    break;
                case RetentionLedgerEntryType.Reversal:
                    if (entry.ReversesEntryId is { } reversedId && byId.TryGetValue(reversedId, out var original))
                    {
                        if (original.EntryType == RetentionLedgerEntryType.Held)
                        {
                            held -= entry.Amount;
                        }
                        else if (original.EntryType == RetentionLedgerEntryType.Released)
                        {
                            released -= entry.Amount;
                        }
                    }

                    break;
            }
        }

        held = Math.Round(held, 4, MidpointRounding.AwayFromZero);
        released = Math.Round(released, 4, MidpointRounding.AwayFromZero);
        var balance = Math.Round(held - released, 4, MidpointRounding.AwayFromZero);
        return new RetentionLedgerTotals(held, released, balance);
    }

    public static decimal ComputeStageReleasable(
        decimal totalHeld,
        decimal releasePctOfHeld,
        decimal alreadyReleasedForStage,
        decimal currentLedgerBalance,
        int roundingScale)
    {
        if (totalHeld <= 0m || releasePctOfHeld <= 0m || currentLedgerBalance <= 0m)
        {
            return 0m;
        }

        var rawStageAllowance = totalHeld * releasePctOfHeld / 100m;
        var roundedAllowance = Math.Round(rawStageAllowance, roundingScale, MidpointRounding.AwayFromZero);
        var remainingForStage = roundedAllowance - alreadyReleasedForStage;
        if (remainingForStage <= 0m)
        {
            return 0m;
        }

        return Math.Min(remainingForStage, currentLedgerBalance);
    }

    public static RetentionGateEvaluation EvaluateGate(
        ContractRetentionReleaseRule rule,
        IReadOnlyDictionary<CloseoutHandoverType, CloseoutGateFact> factsByHandoverType,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(factsByHandoverType);

        var requiredHandover = rule.Stage == RetentionReleaseStage.PreliminaryHandover
            ? CloseoutHandoverType.Preliminary
            : CloseoutHandoverType.Final;

        if (!factsByHandoverType.TryGetValue(requiredHandover, out var fact) ||
            fact.HandoverCompletedOn is not { } completedOn)
        {
            return new RetentionGateEvaluation(
                false,
                $"Missing completed {requiredHandover.ToDbString()} handover.",
                fact?.OpenCriticalPunchCount,
                null,
                null,
                fact?.HandoverPackageId);
        }

        DateOnly? dlpEligibleOn = null;
        if (rule.Stage == RetentionReleaseStage.AfterDlp)
        {
            var months = rule.DlpMonthsAfter ?? 0;
            dlpEligibleOn = completedOn.AddMonths(months);
            if (dlpEligibleOn > today)
            {
                return new RetentionGateEvaluation(
                    false,
                    $"DLP period has not elapsed until {dlpEligibleOn:yyyy-MM-dd}.",
                    fact.OpenCriticalPunchCount,
                    completedOn,
                    dlpEligibleOn,
                    fact.HandoverPackageId);
            }
        }

        if (rule.RequiresNoOpenCriticalPunch && fact.OpenCriticalPunchCount > 0)
        {
            return new RetentionGateEvaluation(
                false,
                $"Open critical punch items ({fact.OpenCriticalPunchCount}) block retention release.",
                fact.OpenCriticalPunchCount,
                completedOn,
                dlpEligibleOn,
                fact.HandoverPackageId);
        }

        return new RetentionGateEvaluation(
            true,
            null,
            fact.OpenCriticalPunchCount,
            completedOn,
            dlpEligibleOn,
            fact.HandoverPackageId);
    }
}
