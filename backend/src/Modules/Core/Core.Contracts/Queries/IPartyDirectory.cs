using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Used by Procurement (PRC-401) and Contracts to validate party references at write time.
/// </summary>
public interface IPartyDirectory
{
    Task<Result<PartyInfo>> ValidateActiveAsync(
        Guid partyId, string? requiredRole = null, CancellationToken ct = default);

    Task<bool> ExistsAsync(Guid partyId, CancellationToken ct = default);
}

public sealed record PartyInfo(
    Guid Id, string PartyNo, string? NameAr, string? NameEn,
    string Status, string[] Roles);
