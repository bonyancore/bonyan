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

    /// <summary>
    /// BR-COR-24: true when the block covers <paramref name="scope"/>. A block of either scope stops
    /// <c>new_orders</c>; only an <c>all</c> block stops <c>all</c>.
    /// </summary>
    Task<bool> IsBlockedAsync(Guid partyId, string scope, CancellationToken ct = default);

    /// <summary>BR-COR-26: the verified primary account in that currency, or null.</summary>
    Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(
        Guid partyId, string currency, CancellationToken ct = default);

    Task<PartyInfo?> GetAsync(Guid partyId, CancellationToken ct = default) =>
        Task.FromResult<PartyInfo?>(null);

    Task<IReadOnlyList<PartyInfo>> SearchAsync(
        string? query = null, string? role = null, int limit = 20, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PartyInfo>>(Array.Empty<PartyInfo>());
}

public sealed record PartyBankAccountInfo(
    Guid Id, Guid PartyId, string BankName, string AccountName, string? Iban, string? Swift, string Currency);

public sealed record PartyInfo(
    Guid Id, string PartyNo, string? NameAr, string? NameEn,
    string Status, string[] Roles);
