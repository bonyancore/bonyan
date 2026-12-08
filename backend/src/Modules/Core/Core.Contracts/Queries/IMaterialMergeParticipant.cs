using System.Data.Common;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// BR-COR-36: a module that stores material ids by value implements this to re-point them inside Core's
/// merge transaction. Throwing rolls the whole merge (or undo) back.
/// </summary>
public interface IMaterialMergeParticipant
{
    string Module { get; }

    /// <summary>Moves references from the merged material to the surviving one and returns how many moved.</summary>
    Task<int> RepointAsync(MaterialMergeContext context, CancellationToken ct = default);

    /// <summary>Reverses what <see cref="RepointAsync"/> did for the same merge.</summary>
    Task UndoAsync(MaterialMergeContext context, CancellationToken ct = default);
}

public sealed record MaterialMergeContext(
    Guid MergeLogId, Guid FromMaterialId, Guid ToMaterialId, DbConnection Connection, DbTransaction Transaction);
