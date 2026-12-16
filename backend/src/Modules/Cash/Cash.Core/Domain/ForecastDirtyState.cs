using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-201 → CSH-202: per-project dirty marker. Receivable/payable changes set
/// <see cref="DirtySince"/> to the change time (debounce) and increment <see cref="Version"/>
/// so a deferred refresh can clear only the version it computed.
/// </summary>
public sealed class ForecastDirtyState
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public DateTimeOffset DirtySince { get; private set; }
    public string Reason { get; private set; } = default!;
    public long Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private ForecastDirtyState() { }

    public static ForecastDirtyState Create(
        Guid tenantId,
        Guid projectId,
        string reason,
        DateTimeOffset now) =>
        new()
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            DirtySince = now,
            Reason = reason,
            Version = 1,
            UpdatedAt = now
        };

    public void Mark(string reason, DateTimeOffset now)
    {
        DirtySince = now;
        Reason = reason;
        Version++;
        UpdatedAt = now;
    }

    /// <summary>
    /// CSH-202: consume a refreshed version without deleting the row. Keeping the row and
    /// incrementing Version prevents a stale worker with an older expected version from
    /// matching a later dirty marker after a delete would have reset Version to 1.
    /// </summary>
    public void Consume()
    {
        DirtySince = DateTimeOffset.MaxValue;
        Version++;
        UpdatedAt = DateTimeOffset.MaxValue;
    }
}
