using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.RequestsForQuotation;

public sealed class QuoteComparisonSnapshot : ITenantScopedEntity
{
    private QuoteComparisonSnapshot() { }

    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public TenantId TenantId { get; set; }
    public string FormulaVersion { get; private set; } = string.Empty;
    public decimal FinancingRateMonthlyPct { get; private set; }
    public decimal CostWeight { get; private set; }
    public decimal LeadTimeWeight { get; private set; }
    public decimal ReliabilityWeight { get; private set; }
    public DateTimeOffset FrozenAt { get; private set; }
    public List<QuoteComparisonSnapshotLine> Lines { get; private set; } = [];

    internal static QuoteComparisonSnapshot Freeze(
        Guid id,
        TenantId tenantId,
        QuoteComparisonResult comparison,
        DateTimeOffset frozenAt)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty)
            throw new ArgumentException("A comparison snapshot requires a valid identity and tenant.");
        if (string.IsNullOrWhiteSpace(comparison.FormulaVersion) || comparison.Lines.Count == 0)
            throw new ArgumentException("A comparison snapshot requires a formula and quote results.");

        return new QuoteComparisonSnapshot
        {
            Id = id,
            TenantId = tenantId,
            RfqId = comparison.RfqId,
            FormulaVersion = comparison.FormulaVersion,
            FinancingRateMonthlyPct = comparison.FinancingRateMonthlyPct,
            CostWeight = comparison.Weights.Cost,
            LeadTimeWeight = comparison.Weights.LeadTime,
            ReliabilityWeight = comparison.Weights.Reliability,
            FrozenAt = frozenAt,
            Lines = comparison.Lines.Select((line, index) => new QuoteComparisonSnapshotLine(
                Guid.CreateVersion7(), id, tenantId, line, index + 1)).ToList()
        };
    }
}

public sealed class QuoteComparisonSnapshotLine : ITenantScopedEntity
{
    private QuoteComparisonSnapshotLine() { }

    internal QuoteComparisonSnapshotLine(
        Guid id,
        Guid snapshotId,
        TenantId tenantId,
        QuoteComparisonLine comparison,
        int rowNo)
    {
        Id = id;
        SnapshotId = snapshotId;
        TenantId = tenantId;
        QuoteId = comparison.QuoteId;
        RowNo = rowNo;
        LandedAmount = comparison.LandedAmount;
        CreditValueAmount = comparison.CreditValueAmount;
        AdvanceCostAmount = comparison.AdvanceCostAmount;
        EffectiveAmount = comparison.EffectiveAmount;
        LeadTimeDays = comparison.LeadTimeDays;
        ReliabilityScore = comparison.ReliabilityScore;
        CostScore = comparison.CostScore;
        LeadTimeScore = comparison.LeadTimeScore;
        TotalScore = comparison.TotalScore;
        Rank = comparison.Rank;
        ExclusionReason = comparison.ExclusionReason;
        PriceAboveRecent = comparison.PriceAboveRecent;
    }

    public Guid Id { get; private set; }
    public Guid SnapshotId { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid QuoteId { get; private set; }
    public int RowNo { get; private set; }
    public decimal LandedAmount { get; private set; }
    public decimal CreditValueAmount { get; private set; }
    public decimal AdvanceCostAmount { get; private set; }
    public decimal EffectiveAmount { get; private set; }
    public int LeadTimeDays { get; private set; }
    public decimal ReliabilityScore { get; private set; }
    public decimal? CostScore { get; private set; }
    public decimal? LeadTimeScore { get; private set; }
    public decimal? TotalScore { get; private set; }
    public int? Rank { get; private set; }
    public string? ExclusionReason { get; private set; }
    public bool PriceAboveRecent { get; private set; }
}
