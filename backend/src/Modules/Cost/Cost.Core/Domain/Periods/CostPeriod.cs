using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Periods;

/// <summary>
/// One calendar month of one project's cost period (spec 08 §5.4). A period is prepared, then closed
/// by somebody other than the preparer (BR-X-07 segregation of duties), and can be reopened with a
/// reason. Re-closing increments <see cref="SnapshotVersion"/> so older snapshots stay readable.
/// </summary>
public sealed class CostPeriod : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private CostPeriod() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public int Year { get; private set; }
    public int Month { get; private set; }
    public CostPeriodStatus Status { get; private set; }
    public Guid? PreparedBy { get; private set; }
    public DateTimeOffset? PreparedAt { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public Guid? ReopenedBy { get; private set; }
    public DateTimeOffset? ReopenedAt { get; private set; }
    public string? ReopenReason { get; private set; }
    public int SnapshotVersion { get; private set; }

    public PeriodKey Key => PeriodKey.FromYearMonth(Year, Month);

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    /// <summary>Creates an open period for a month that has no row yet.</summary>
    public static CostPeriod Create(Guid id, TenantId tenantId, Guid projectId, PeriodKey key)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Period id cannot be empty.", nameof(id));
        }

        if (projectId == Guid.Empty)
        {
            throw new DomainRuleViolation("cost.period_project_required");
        }

        tenantId.EnsureValid();

        return new CostPeriod
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            Year = key.Year,
            Month = key.Month,
            Status = CostPeriodStatus.Open,
            SnapshotVersion = 0
        };
    }

    /// <summary>
    /// Records who prepared the period. Preparing an already-prepared period is a no-op for the
    /// original preparer and a state error for anybody else, so the record of who prepared it cannot
    /// be quietly reassigned to dodge the segregation-of-duties rule.
    /// </summary>
    public void Prepare(Guid actorId, DateTimeOffset at)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("Actor id cannot be empty.", nameof(actorId));
        }

        if (Status == CostPeriodStatus.Closed)
        {
            throw new DomainRuleViolation("cost.period_closed");
        }

        if (PreparedBy is { } existing && existing != actorId)
        {
            throw new DomainRuleViolation("cost.period_already_prepared");
        }

        PreparedBy = actorId;
        PreparedAt ??= at;
    }

    /// <summary>
    /// Closes the period. It must be prepared first, and the closer must not be the preparer
    /// (BR-X-07). Closing an already-closed period is a state error, which is what makes two
    /// simultaneous closes resolve to exactly one winner.
    /// </summary>
    public void Close(Guid actorId, DateTimeOffset at)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("Actor id cannot be empty.", nameof(actorId));
        }

        if (Status == CostPeriodStatus.Closed)
        {
            throw new DomainRuleViolation("cost.invalid_state_transition");
        }

        if (PreparedBy is null)
        {
            throw new DomainRuleViolation("cost.period_not_ready");
        }

        if (PreparedBy == actorId)
        {
            throw new DomainRuleViolation("cost.period_sod");
        }

        Status = CostPeriodStatus.Closed;
        ClosedBy = actorId;
        ClosedAt = at;
        ReopenedBy = null;
        ReopenedAt = null;
        ReopenReason = null;
        SnapshotVersion++;
    }

    /// <summary>
    /// Reopens a closed period. A reason is mandatory and must not be blank, because a reopen is the
    /// one action that lets postings land in a period somebody already signed off.
    /// </summary>
    public void Reopen(Guid actorId, string? reason, DateTimeOffset at)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("Actor id cannot be empty.", nameof(actorId));
        }

        var normalized = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (normalized is null)
        {
            throw new DomainRuleViolation("cost.reason_required");
        }

        if (Status != CostPeriodStatus.Closed)
        {
            throw new DomainRuleViolation("cost.invalid_state_transition");
        }

        Status = CostPeriodStatus.Reopened;
        ReopenedBy = actorId;
        ReopenedAt = at;
        ReopenReason = normalized;
    }

    /// <summary>True while postings may land in this period.</summary>
    public bool IsOpen => Status is CostPeriodStatus.Open or CostPeriodStatus.Reopened;
}
