using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>
/// What one material merge changed, kept so it can be undone. <c>merge_log</c> stays append-only;
/// the undo is recorded here.
/// </summary>
public sealed class MaterialMergeJournal : ITenantScopedEntity
{
    private MaterialMergeJournal() { }

    public Guid            MergeLogId { get; private set; }
    public TenantId        TenantId   { get; set; }
    /// <summary>jsonb: ids and previous values of every changed row.</summary>
    public string          Snapshot   { get; private set; } = "{}";
    public DateTimeOffset? UndoneAt   { get; private set; }
    public Guid?           UndoneBy   { get; private set; }
    public string?         UndoReason { get; private set; }

    public static MaterialMergeJournal Create(Guid mergeLogId, TenantId tenantId, string snapshotJson) =>
        new() { MergeLogId = mergeLogId, TenantId = tenantId, Snapshot = snapshotJson };
}
