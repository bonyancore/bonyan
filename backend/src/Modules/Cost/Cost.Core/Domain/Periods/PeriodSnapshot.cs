using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Periods;

/// <summary>
/// The record of one close of a period (spec 08 §5.4). Append-only: a reopen followed by a re-close
/// writes a new row with the next <see cref="SnapshotVersion"/> and the earlier row is never touched,
/// so the totals a period was signed off on stay auditable. CST-202 fills <see cref="Totals"/> with
/// the ledger's per-measure figures at close time.
/// </summary>
public sealed class PeriodSnapshot : ITenantScopedEntity, IAuditableEntity
{
    private PeriodSnapshot() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid PeriodId { get; private set; }
    public int SnapshotVersion { get; private set; }
    public DateTimeOffset ClosedAt { get; private set; }
    public Guid ClosedBy { get; private set; }

    /// <summary>
    /// The per-measure totals at close time, as JSON. Null until CST-202 wires the ledger reader; the
    /// column exists now so the snapshot shape does not change when it does.
    /// </summary>
    public string? Totals { get; private set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static PeriodSnapshot Create(
        Guid id,
        TenantId tenantId,
        Guid periodId,
        int snapshotVersion,
        Guid closedBy,
        DateTimeOffset closedAt,
        string? totals = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Snapshot id cannot be empty.", nameof(id));
        }

        if (periodId == Guid.Empty)
        {
            throw new ArgumentException("Period id cannot be empty.", nameof(periodId));
        }

        if (snapshotVersion < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(snapshotVersion), snapshotVersion, "Snapshot versions start at 1.");
        }

        tenantId.EnsureValid();

        return new PeriodSnapshot
        {
            Id = id,
            TenantId = tenantId,
            PeriodId = periodId,
            SnapshotVersion = snapshotVersion,
            ClosedBy = closedBy,
            ClosedAt = closedAt,
            Totals = totals
        };
    }
}
