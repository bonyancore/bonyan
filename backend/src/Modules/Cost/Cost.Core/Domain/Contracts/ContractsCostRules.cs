using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Kernel;

namespace Construction.Cost.Core.Domain.Contracts;

/// <summary>
/// Pure mapping and money rules for Contracts events that feed Cost (CST-208b). The domain never
/// references another module's event types; the ACL in <c>Cost.Infrastructure</c> translates the
/// Contracts payloads into the domain shapes below.
/// </summary>
public static class ContractsCostRules
{
    public const int MoneyScale = 4;

    public static readonly IReadOnlySet<string> VariationTypes =
        new HashSet<string>(StringComparer.Ordinal) { "addition", "omission", "substitution" };

    public static decimal Round4(decimal value) => BudgetMath.Round4(value);

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(normalized) || normalized.Length != 3)
        {
            throw new DomainRuleViolation(CostErrorCodes.CurrencyNotSupported);
        }

        return normalized;
    }

    public static string NormalizeVariationType(string? variationType)
    {
        var normalized = variationType?.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(normalized) || !VariationTypes.Contains(normalized))
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        return normalized;
    }

    /// <summary>
    /// Checks the certified certificate arithmetic that survives the event contract: gross and the
    /// deductions are non-negative, payable is net plus VAT, and net never exceeds gross less
    /// retention and advance recovery (deductions are the remaining non-negative term).
    /// </summary>
    public static CertifiedRevenueAmounts ValidateRevenueAmounts(
        decimal certifiedGross,
        decimal certifiedRetention,
        decimal certifiedAdvanceRecovery,
        decimal certifiedNet,
        decimal certifiedVat,
        decimal certifiedPayable)
    {
        var gross = Round4(certifiedGross);
        var retention = Round4(certifiedRetention);
        var advanceRecovery = Round4(certifiedAdvanceRecovery);
        var net = Round4(certifiedNet);
        var vat = Round4(certifiedVat);
        var payable = Round4(certifiedPayable);

        if (gross < 0m || retention < 0m || advanceRecovery < 0m || vat < 0m)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (payable != net + vat)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (net > gross - retention - advanceRecovery)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        return new CertifiedRevenueAmounts(gross, retention, advanceRecovery, net, vat, payable);
    }

    /// <summary>
    /// Allocates certified gross revenue to the event's work-package lines. Per-line rounding can
    /// leave a few 0.0001 units away from the certified gross; the residual is absorbed by the
    /// largest line so the lines always add up to the header amount exactly. A difference larger
    /// than per-line rounding tolerance is rejected instead of silently changed.
    /// </summary>
    public static IReadOnlyList<RevenueLineAllocation> AllocateRevenue(
        decimal certifiedGross,
        IReadOnlyList<RevenueLineAllocation>? lines)
    {
        var gross = Round4(certifiedGross);

        if (gross < 0m)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var source = lines ?? [];

        if (source.Count == 0)
        {
            return gross == 0m ? [] : [new RevenueLineAllocation(null, gross)];
        }

        var rounded = new List<RevenueLineAllocation>(source.Count);

        foreach (var line in source)
        {
            if (line.WorkPackageId is not { } workPackageId || workPackageId == Guid.Empty)
            {
                throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
            }

            if (line.Amount < 0m)
            {
                throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
            }

            rounded.Add(new RevenueLineAllocation(workPackageId, Round4(line.Amount)));
        }

        var sum = rounded.Sum(line => line.Amount);
        var residual = Round4(gross - sum);
        var tolerance = 0.0001m * rounded.Count;

        if (Math.Abs(residual) > tolerance)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (residual != 0m)
        {
            var index = 0;

            for (var candidate = 1; candidate < rounded.Count; candidate++)
            {
                var current = rounded[index];
                var next = rounded[candidate];

                if (next.Amount > current.Amount
                    || (next.Amount == current.Amount
                        && next.WorkPackageId!.Value.CompareTo(current.WorkPackageId!.Value) < 0))
                {
                    index = candidate;
                }
            }

            var adjusted = Round4(rounded[index].Amount + residual);

            if (adjusted < 0m)
            {
                throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
            }

            rounded[index] = rounded[index] with { Amount = adjusted };
        }

        return rounded
            .Where(line => line.Amount != 0m)
            .OrderBy(line => line.WorkPackageId)
            .ToList();
    }
}

public sealed record CertifiedRevenueAmounts(
    decimal Gross,
    decimal Retention,
    decimal AdvanceRecovery,
    decimal Net,
    decimal Vat,
    decimal Payable);

public sealed record RevenueLineAllocation(Guid? WorkPackageId, decimal Amount);

/// <summary>
/// Where a revenue certification lands in the cost period calendar. Mirrors the ledger writer:
/// a closed month either rolls forward with the original date kept, or parks the certification in
/// suspense so nothing enters a signed-off month and nothing is lost.
/// </summary>
public sealed record RevenuePostingPlacement(
    Guid? PeriodId,
    DateOnly? OriginalPostingDate,
    bool IsLatePosting,
    bool IsSuspended);

/// <summary>The validated, mapped shape of one certified payment application before persistence.</summary>
public sealed class CertifiedRevenueDraft
{
    private CertifiedRevenueDraft(
        Guid projectId,
        Guid contractId,
        Guid applicationId,
        Guid certificateId,
        string currency,
        CertifiedRevenueAmounts amounts,
        DateOnly certifiedDate,
        DateOnly dueDate,
        IReadOnlyList<RevenueLineAllocation> lines)
    {
        ProjectId = projectId;
        ContractId = contractId;
        ApplicationId = applicationId;
        CertificateId = certificateId;
        Currency = currency;
        Amounts = amounts;
        CertifiedDate = certifiedDate;
        DueDate = dueDate;
        Lines = lines;
    }

    public Guid ProjectId { get; }
    public Guid ContractId { get; }
    public Guid ApplicationId { get; }
    public Guid CertificateId { get; }
    public string Currency { get; }
    public CertifiedRevenueAmounts Amounts { get; }
    public DateOnly CertifiedDate { get; }
    public DateOnly DueDate { get; }
    public IReadOnlyList<RevenueLineAllocation> Lines { get; }

    public static CertifiedRevenueDraft Create(
        Guid projectId,
        Guid contractId,
        Guid applicationId,
        Guid certificateId,
        string? currency,
        decimal certifiedGross,
        decimal certifiedRetention,
        decimal certifiedAdvanceRecovery,
        decimal certifiedNet,
        decimal certifiedVat,
        decimal certifiedPayable,
        DateOnly certifiedDate,
        DateOnly dueDate,
        IReadOnlyList<RevenueLineAllocation>? byWorkPackage)
    {
        if (projectId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LedgerProjectRequired);
        }

        if (contractId == Guid.Empty || applicationId == Guid.Empty || certificateId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var normalizedCurrency = ContractsCostRules.NormalizeCurrency(currency);
        var amounts = ContractsCostRules.ValidateRevenueAmounts(
            certifiedGross, certifiedRetention, certifiedAdvanceRecovery,
            certifiedNet, certifiedVat, certifiedPayable);
        var lines = ContractsCostRules.AllocateRevenue(amounts.Gross, byWorkPackage);

        return new CertifiedRevenueDraft(
            projectId,
            contractId,
            applicationId,
            certificateId,
            normalizedCurrency,
            amounts,
            certifiedDate,
            dueDate,
            lines);
    }
}
