using Construction.Cost.Contracts.Ledger;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Ledger;

/// <summary>
/// One row of the cost ledger (CST-202, spec 08 §4.3). Append-only: there is no setter that changes an
/// amount and no updated-at pair, because a posted cost is never edited — a mistake is corrected by a
/// reversal or a reclass that points back at it.
/// </summary>
public sealed class CostEntry : ITenantScopedEntity
{
    private CostEntry() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public Guid? CostCodeId { get; private set; }
    public string? CostCategory { get; private set; }
    public CostMeasure Measure { get; private set; }
    public EntryKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "SAR";
    public decimal FxRate { get; private set; } = 1m;
    public decimal AmountBase { get; private set; }
    public decimal VatAmountBase { get; private set; }
    public DateOnly PostingDate { get; private set; }
    public DateOnly? OriginalPostingDate { get; private set; }
    public bool IsLatePosting { get; private set; }
    public Guid PeriodId { get; private set; }
    public string SourceType { get; private set; } = string.Empty;
    public Guid SourceId { get; private set; }
    public Guid? SourceLineId { get; private set; }
    public int SourceVersion { get; private set; }
    public string PostingKey { get; private set; } = string.Empty;
    public Guid? ReversesEntryId { get; private set; }
    public Guid? GroupId { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Builds an entry from a validated draft. The caller (the writer) has already resolved the period
    /// and the base currency; everything this method does is derive the base amount and record the
    /// resolved period, so the writer cannot accidentally compute money twice differently.
    /// </summary>
    public static CostEntry Create(
        Guid id,
        TenantId tenantId,
        LedgerEntryDraft draft,
        Guid periodId,
        decimal fxRate,
        DateTimeOffset createdAt,
        bool isLatePosting,
        DateOnly? originalPostingDate)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Entry id cannot be empty.", nameof(id));
        }

        if (periodId == Guid.Empty)
        {
            throw new ArgumentException("A ledger entry always belongs to a period.", nameof(periodId));
        }

        tenantId.EnsureValid();

        return new CostEntry
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = draft.ProjectId,
            WorkPackageId = draft.WorkPackageId,
            CostCodeId = draft.CostCodeId,
            CostCategory = string.IsNullOrEmpty(draft.CostCategory) ? null : draft.CostCategory,
            Measure = draft.Measure,
            Kind = draft.Kind,
            Amount = decimal.Round(draft.Amount, LedgerRules.MoneyScale, MidpointRounding.AwayFromZero),
            Currency = draft.Currency.Trim().ToUpperInvariant(),
            FxRate = fxRate,
            AmountBase = LedgerRules.ToBase(draft.Amount, fxRate),
            VatAmountBase = decimal.Round(draft.VatAmountBase, LedgerRules.MoneyScale, MidpointRounding.AwayFromZero),
            PostingDate = draft.PostingDate,
            OriginalPostingDate = originalPostingDate,
            IsLatePosting = isLatePosting,
            PeriodId = periodId,
            SourceType = draft.SourceType.Trim(),
            SourceId = draft.SourceId,
            SourceLineId = draft.SourceLineId,
            SourceVersion = draft.SourceVersion,
            PostingKey = draft.PostingKey,
            ReversesEntryId = draft.ReversesEntryId,
            GroupId = draft.GroupId,
            Reason = string.IsNullOrWhiteSpace(draft.Reason) ? null : draft.Reason.Trim(),
            CreatedAt = createdAt
        };
    }
}
