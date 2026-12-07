namespace Construction.Core.Core.Domain.Parties;

/// <summary>
/// Append-only row of <c>core.merge_log</c> (107-C). Never updated or deleted.
/// Doubles as the redirect table: a lookup of <see cref="FromId"/> resolves to <see cref="ToId"/>.
/// </summary>
public sealed class MergeLog
{
    private MergeLog() { }

    public Guid           Id              { get; private set; }
    public Guid           TenantId        { get; private set; }
    public string         EntityType      { get; private set; } = default!;   // party / material
    public Guid           FromId          { get; private set; }
    public Guid           ToId            { get; private set; }
    public Guid           MergedBy        { get; private set; }
    public DateTimeOffset MergedAt        { get; private set; }
    public string         Reason          { get; private set; } = default!;
    /// <summary>jsonb: rows re-pointed per module/column.</summary>
    public string         RepointedCounts { get; private set; } = "{}";
    public DateTimeOffset UndoUntil       { get; private set; }

    public static MergeLog Create(
        Guid id, Guid tenantId, string entityType, Guid fromId, Guid toId,
        Guid mergedBy, DateTimeOffset mergedAt, string reason,
        string repointedCountsJson, DateTimeOffset undoUntil)
    {
        if (fromId == toId) throw new Construction.Kernel.DomainRuleViolation("core.party_merge_self");
        if (string.IsNullOrWhiteSpace(reason)) throw new Construction.Kernel.DomainRuleViolation("core.party_block_reason_required");

        return new MergeLog {
            Id = id, TenantId = tenantId, EntityType = entityType, FromId = fromId, ToId = toId,
            MergedBy = mergedBy, MergedAt = mergedAt, Reason = reason.Trim(),
            RepointedCounts = repointedCountsJson, UndoUntil = undoUntil
        };
    }
}
