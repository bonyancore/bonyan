using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Read-only view of the party master data, consumed by other modules at write time.
/// Procurement (PRC-405) and Contracts must call <see cref="ValidateActiveAsync"/> before they
/// store a party reference, so a blocked or inactive party can never be attached to new work.
/// </summary>
public interface IPartyDirectory
{
    /// <summary>
    /// Validates that a party exists and may be referenced for new work: it must be
    /// <c>active</c> and, when <paramref name="requiredRole"/> is given, hold that role.
    /// A blocked, inactive, pending or merged party fails with a specific error code so the
    /// caller can tell the user which rule stopped them.
    /// </summary>
    Task<Result<PartyInfo>> ValidateActiveAsync(
        Guid partyId, string? requiredRole = null, CancellationToken ct = default);

    /// <summary>Existence check that ignores status. Use <see cref="ValidateActiveAsync"/> to gate writes.</summary>
    Task<bool> ExistsAsync(Guid partyId, CancellationToken ct = default);

    /// <summary>Raw lookup for display purposes. Returns null when the party does not exist.</summary>
    Task<PartyDirectoryItem?> FindAsync(Guid id, CancellationToken ct = default);
}

/// <summary>A party as seen by another module: identity, display names, status and roles.</summary>
public sealed record PartyInfo(
    Guid Id, string PartyNo, string? NameAr, string? NameEn,
    string Status, IReadOnlyList<string> Roles);
