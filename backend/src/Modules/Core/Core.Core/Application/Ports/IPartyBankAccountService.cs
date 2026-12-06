using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>107-B: party bank accounts and the verification workflow.</summary>
public interface IPartyBankAccountService
{
    /// <param name="revealAccountNo">True only for callers holding <c>core.party.bank_view</c>; otherwise the account number is masked.</param>
    Task<Result<IReadOnlyList<BankAccountSummary>>> ListAsync(
        Guid partyId, bool revealAccountNo, CancellationToken ct = default);

    Task<Result<BankAccountSummary>> CreateAsync(
        Guid partyId, Guid actorId, CreateBankAccountRequest request, CancellationToken ct = default);

    Task<Result<BankAccountSummary>> VerifyAsync(
        Guid partyId, Guid accountId, Guid actorId, VerifyBankAccountRequest request, DateTimeOffset now,
        CancellationToken ct = default);

    Task<Result<BankAccountSummary>> RejectAsync(
        Guid partyId, Guid accountId, RejectBankAccountRequest request, CancellationToken ct = default);

    Task<Result<BankAccountSummary>> DeactivateAsync(
        Guid partyId, Guid accountId, CancellationToken ct = default);
}
