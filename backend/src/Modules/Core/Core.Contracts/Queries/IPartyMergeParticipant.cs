using System.Data.Common;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// BR-COR-28: a module that stores party ids by value implements this to re-point them inside Core's
/// merge transaction. Throwing rolls the whole merge (or undo) back.
/// </summary>
public interface IPartyMergeParticipant
{
    string Module { get; }

    /// <summary>Moves references from the merged party to the surviving one and returns how many moved.</summary>
    Task<int> RepointAsync(PartyMergeContext context, CancellationToken ct = default);

    /// <summary>Reverses what <see cref="RepointAsync"/> did for the same merge.</summary>
    Task UndoAsync(PartyMergeContext context, CancellationToken ct = default);
}

public sealed record PartyMergeContext(
    Guid MergeLogId, Guid FromPartyId, Guid ToPartyId, DbConnection Connection, DbTransaction Transaction);
