using Construction.Cost.Contracts.Ledger;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Ledger;

/// <summary>
/// A posting the tenant's late-posting policy refused to put in a closed period (spec 08 §5.4, BR-CST-26
/// <c>suspend</c>). It is parked with everything needed to post it later, once the period is reopened,
/// so nothing is silently dropped and nothing enters a signed-off month.
/// </summary>
public sealed class PostingSuspense : ITenantScopedEntity
{
    private PostingSuspense() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid? PeriodId { get; private set; }
    public CostMeasure Measure { get; private set; }
    public EntryKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "SAR";
    public decimal? FxRate { get; private set; }
    public decimal VatAmountBase { get; private set; }
    public DateOnly PostingDate { get; private set; }
    public string SourceType { get; private set; } = string.Empty;
    public Guid SourceId { get; private set; }
    public Guid? SourceLineId { get; private set; }
    public int SourceVersion { get; private set; }
    public string PostingKey { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static PostingSuspense Park(Guid id, TenantId tenantId, LedgerEntryDraft draft,
        Guid? periodId, DateTimeOffset createdAt)
    {
        return ParkCore(id, tenantId, draft, periodId, createdAt);
    }

    private static PostingSuspense ParkCore(Guid id, TenantId tenantId, LedgerEntryDraft draft,
        Guid? periodId, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Suspense id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        return new PostingSuspense
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = draft.ProjectId,
            PeriodId = periodId,
            Measure = draft.Measure,
            Kind = draft.Kind,
            Amount = draft.Amount,
            Currency = draft.Currency.Trim().ToUpperInvariant(),
            FxRate = draft.FxRate,
            VatAmountBase = draft.VatAmountBase,
            PostingDate = draft.PostingDate,
            SourceType = draft.SourceType.Trim(),
            SourceId = draft.SourceId,
            SourceLineId = draft.SourceLineId,
            SourceVersion = draft.SourceVersion,
            PostingKey = draft.PostingKey,
            Reason = string.IsNullOrWhiteSpace(draft.Reason) ? null : draft.Reason.Trim(),
            CreatedAt = createdAt
        };
    }
}
