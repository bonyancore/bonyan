using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IPartyBankAccountService
{
    Task<Result<PartyBankAccountSummary>> AddAsync(Guid partyId, Guid actor, AddPartyBankAccountRequest request, CancellationToken ct = default);
    Task<Result<PartyBankAccountSummary>> VerifyAsync(Guid partyId, Guid accountId, Guid actor, CancellationToken ct = default);
    Task<Result<PartyBankAccountSummary>> RejectAsync(Guid partyId, Guid accountId, Guid actor, string reason, CancellationToken ct = default);
    Task<Result<PartyBankAccountSummary>> SupersedeAsync(Guid partyId, Guid accountId, Guid actor, Guid replacementAccountId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<PartyBankAccountSummary>>> ListAsync(Guid partyId, CancellationToken ct = default);}

public interface IPartyMergeService
{
    Task<Result<IReadOnlyList<PartyDuplicateCandidateSummary>>> ListCandidatesAsync(Guid partyId, CancellationToken ct = default);
    Task<Result<PartyDuplicateCandidateSummary>> ReviewAsync(Guid candidateId, Guid actor, string decision, CancellationToken ct = default);
    Task<Result<PartyMergeResult>> MergeAsync(Guid sourcePartyId, Guid actor, MergePartyRequest request, CancellationToken ct = default);

    /// <summary>
    /// The append-only merge audit trail, newest first. Callers use it to answer "where did this
    /// party go?" after a merge, and to review who merged what and why.
    /// </summary>
    Task<Result<IReadOnlyList<PartyMergeLogEntry>>> ListMergeLogAsync(
        Guid? partyId = null, CancellationToken ct = default);
}
