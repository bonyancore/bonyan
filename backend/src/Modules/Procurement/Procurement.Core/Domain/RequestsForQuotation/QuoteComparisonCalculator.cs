using Construction.Kernel;

namespace Construction.Procurement.Core.Domain.RequestsForQuotation;

public sealed record QuoteComparisonWeights(decimal Cost = 70m, decimal LeadTime = 15m, decimal Reliability = 15m)
{
    public void Validate()
    {
        if (Cost < 0 || LeadTime < 0 || Reliability < 0 || Cost + LeadTime + Reliability != 100m)
            throw new DomainRuleViolation("procurement.comparison_weights_invalid", "Comparison weights must be non-negative and sum to 100.");
    }
}

public sealed record SupplierComparisonFacts(bool IsBlocked, decimal? ReliabilityScore);

public sealed record QuoteComparisonLine(
    Guid QuoteId,
    decimal LandedAmount,
    decimal CreditValueAmount,
    decimal AdvanceCostAmount,
    decimal EffectiveAmount,
    int LeadTimeDays,
    decimal ReliabilityScore,
    decimal? CostScore,
    decimal? LeadTimeScore,
    decimal? TotalScore,
    int? Rank,
    string? ExclusionReason,
    bool PriceAboveRecent);

public sealed record QuoteComparisonResult(
    Guid RfqId,
    string FormulaVersion,
    QuoteComparisonWeights Weights,
    decimal FinancingRateMonthlyPct,
    IReadOnlyList<QuoteComparisonLine> Lines);

public static class QuoteComparisonCalculator
{
    public const string FormulaVersion = "manual-1";
    public const decimal DefaultReliabilityScore = 70m;
    public const decimal PriceAboveRecentPct = 5m;

    public static QuoteComparisonResult Compute(
        Rfq rfq,
        IReadOnlyCollection<Quote> quotes,
        IReadOnlyDictionary<Guid, SupplierComparisonFacts> supplierFacts,
        decimal financingRateMonthlyPct,
        QuoteComparisonWeights? weights,
        DateOnly today,
        IReadOnlySet<Guid>? includePartialQuoteIds = null,
        IReadOnlyDictionary<Guid, decimal>? recentUnitPriceByRfqLineId = null)
    {
        ArgumentNullException.ThrowIfNull(rfq);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(supplierFacts);
        if (financingRateMonthlyPct < 0)
            throw new DomainRuleViolation("procurement.financing_rate_invalid", "The financing rate cannot be negative.");
        if (quotes.Count == 0)
            throw new DomainRuleViolation("procurement.no_quotes", "There are no quotes to compare.");

        var activeWeights = weights ?? new QuoteComparisonWeights();
        activeWeights.Validate();
        if (supplierFacts.Values.Any(fact => fact.ReliabilityScore is < 0 or > 100) ||
            recentUnitPriceByRfqLineId?.Values.Any(price => price < 0m) == true)
            throw new DomainRuleViolation("procurement.comparison_supplier_facts_invalid", "Supplier scores and recent prices must be non-negative and scores cannot exceed 100.");
        var rfqLines = rfq.Lines.ToDictionary(line => line.Id);
        var results = quotes
            .Where(quote => quote.RfqId == rfq.Id && quote.IsCurrent)
            .Select(quote => CalculateLine(rfq, quote, rfqLines, supplierFacts, financingRateMonthlyPct, today,
                includePartialQuoteIds?.Contains(quote.Id) == true, recentUnitPriceByRfqLineId))
            .ToArray();
        if (results.Length == 0)
            throw new DomainRuleViolation("procurement.no_quotes", "There are no current quotes for this RFQ.");

        var eligible = results.Where(line => line.ExclusionReason is null).ToArray();
        if (eligible.Length == 0)
            return new QuoteComparisonResult(rfq.Id, FormulaVersion, activeWeights, financingRateMonthlyPct, results);

        var minimumEffective = eligible.Min(line => line.EffectiveAmount);
        var minimumLead = Math.Max(eligible.Min(line => line.LeadTimeDays), 1);
        var ranked = eligible.Select(line =>
        {
            var costScore = line.EffectiveAmount == 0m
                ? (minimumEffective == 0m ? 100m : 0m)
                : Round(100m * minimumEffective / line.EffectiveAmount);
            var leadScore = Round(100m * minimumLead / Math.Max(line.LeadTimeDays, 1));
            var totalScore = Round((activeWeights.Cost * costScore + activeWeights.LeadTime * leadScore +
                                    activeWeights.Reliability * line.ReliabilityScore) / 100m);
            return line with { CostScore = costScore, LeadTimeScore = leadScore, TotalScore = totalScore };
        })
        .OrderByDescending(line => line.TotalScore)
        .ThenBy(line => line.EffectiveAmount)
        .ThenBy(line => quotes.Single(quote => quote.Id == line.QuoteId).ReceivedOn)
        .ThenBy(line => line.QuoteId)
        .ToArray();

        var ranks = ranked.Select((line, index) => (line.QuoteId, Rank: index + 1))
            .ToDictionary(pair => pair.QuoteId, pair => pair.Rank);
        return new QuoteComparisonResult(rfq.Id, FormulaVersion, activeWeights, financingRateMonthlyPct,
            results.Select(line => line.ExclusionReason is null
                ? line with { Rank = ranks[line.QuoteId] }
                : line).ToArray());
    }

    private static QuoteComparisonLine CalculateLine(
        Rfq rfq,
        Quote quote,
        Dictionary<Guid, RfqLine> rfqLines,
        IReadOnlyDictionary<Guid, SupplierComparisonFacts> supplierFacts,
        decimal financingRateMonthlyPct,
        DateOnly today,
        bool includePartial,
        IReadOnlyDictionary<Guid, decimal>? recentUnitPriceByRfqLineId)
    {
        if (quote.Lines.Any(line => !rfqLines.ContainsKey(line.RfqLineId)))
            throw new DomainRuleViolation("procurement.quote_line_reference_invalid", "The quote contains a line that is not part of its RFQ.");

        var hasSupplierFacts = supplierFacts.TryGetValue(quote.SupplierId, out var supplier);
        var lineAmounts = quote.Lines.Select(line =>
        {
            var price = quote.VatIncluded && line.VatRatePct > 0
                ? line.UnitPrice / (1m + line.VatRatePct / 100m)
                : line.UnitPrice;
            return Round(line.Quantity * price * (1m - line.DiscountPct / 100m));
        }).ToArray();
        var landedInQuoteCurrency = Round(lineAmounts.Sum() + quote.TransportAmount + quote.OtherChargesAmount - quote.DiscountAmount);
        var landed = Round(landedInQuoteCurrency * quote.FxRate);
        var leadTime = quote.Lines.Max(line => line.LeadTimeDays);
        var creditValue = Round(landed * financingRateMonthlyPct / 100m * quote.CreditDays / 30m);
        var advanceCost = Round(landed * quote.AdvancePct / 100m * financingRateMonthlyPct / 100m * leadTime / 30m);
        var effective = Round(landed - creditValue + advanceCost);
        var reliability = supplier?.ReliabilityScore ?? DefaultReliabilityScore;

        string? exclusion = null;
        if (!hasSupplierFacts)
            exclusion = QuoteExclusionReason.NotEligible;
        else if (supplier!.IsBlocked)
            exclusion = QuoteExclusionReason.SupplierBlocked;
        else if (quote.IsLate)
            exclusion = QuoteExclusionReason.Late;
        else if (quote.Status != QuoteStatus.Received)
            exclusion = QuoteExclusionReason.NotEligible;
        else if (quote.ValidUntil < today)
            exclusion = QuoteExclusionReason.Expired;
        else if (rfq.NeedByDate.HasValue && today.AddDays(leadTime) > rfq.NeedByDate.Value)
            exclusion = QuoteExclusionReason.TooLate;
        else if (quote.Lines.Any(line => line.SpecMatch == QuoteSpecMatch.NoMatch))
            exclusion = QuoteExclusionReason.SpecNoMatch;
        else if (quote.Lines.Any(line => line.SpecMatch == QuoteSpecMatch.Partial))
            exclusion = QuoteExclusionReason.SpecPartial;
        else if (landedInQuoteCurrency < quote.MinimumOrderAmount)
            exclusion = QuoteExclusionReason.BelowMinimumOrder;
        else if (rfq.Lines.Any(requested =>
                     quote.Lines.SingleOrDefault(line => line.RfqLineId == requested.Id) is not { } line ||
                     line.Quantity < requested.Quantity) && !includePartial)
            exclusion = QuoteExclusionReason.PartialQuantity;

        var priceAboveRecent = quote.Lines.Any(line =>
        {
            if (recentUnitPriceByRfqLineId is null ||
                !recentUnitPriceByRfqLineId.TryGetValue(line.RfqLineId, out var recentUnitPrice) ||
                recentUnitPrice <= 0m)
                return false;

            var netUnitPrice = quote.VatIncluded && line.VatRatePct > 0m
                ? line.UnitPrice / (1m + line.VatRatePct / 100m)
                : line.UnitPrice;
            var baseUnitPrice = Round(netUnitPrice * quote.FxRate);
            return baseUnitPrice > recentUnitPrice * (1m + PriceAboveRecentPct / 100m);
        });

        return new QuoteComparisonLine(quote.Id, landed, creditValue, advanceCost, effective, leadTime,
            reliability, null, null, null, null, exclusion, priceAboveRecent);
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
