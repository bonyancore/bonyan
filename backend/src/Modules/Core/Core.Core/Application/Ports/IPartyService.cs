using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IPartyService
{
    Task<Result<PartyScopesResponse>> GetScopesAsync(Guid id, CancellationToken ct = default);

    Task<Result<PartyScopesResponse>> SetTradeScopesAsync(
        Guid id, SetPartyTradeScopesRequest request, CancellationToken ct = default);

    Task<Result<PartyBlockHistoryEntry>> RequestBlockAsync(
        Guid id, Guid actorId, RequestPartyBlockRequest request, CancellationToken ct = default);

    Task<Result<IReadOnlyList<PartyBlockHistoryEntry>>> ListBlockHistoryAsync(Guid id, CancellationToken ct = default);

    Task<Result<PartyDetail>> CreateAsync(
        Guid actorId, CreatePartyRequest request, CancellationToken ct = default);

    Task<Result<PartyDetail>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<IReadOnlyList<PartySummary>>> ListAsync(
        string? status = null, string? role = null, string? q = null,
        CancellationToken ct = default);

    Task<Result<PartyDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdatePartyRequest request, CancellationToken ct = default);

    /// <summary>Same as above with the If-Match row version of <c>PATCH /parties/{id}</c>.</summary>
    Task<Result<PartyDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdatePartyRequest request, uint? expectedRowVersion, CancellationToken ct = default);

    Task<Result<PartyDetail>> ApproveAsync(Guid id, Guid approverId, CancellationToken ct = default);

    Task<Result<PartyDetail>> RejectAsync(
        Guid id, Guid actorId, RejectPartyRequest request, CancellationToken ct = default);

    Task<Result<PartyDetail>> BlockAsync(
        Guid id, Guid actorId, BlockPartyRequest request,
        DateTimeOffset now, CancellationToken ct = default);

    Task<Result<PartyDetail>> UnblockAsync(
        Guid id, Guid actorId, UnblockPartyRequest request, CancellationToken ct = default);

    /// <param name="actorIsOwnerExecutive">
    /// Required to lift a block whose reason is <c>fraud_suspected</c> (state machine §5). The endpoint sets it from the caller's role.
    /// </param>
    Task<Result<PartyDetail>> UnblockAsync(
        Guid id, Guid actorId, UnblockPartyRequest request, bool actorIsOwnerExecutive, CancellationToken ct = default);

    Task<Result<PartyDetail>> DeactivateAsync(Guid id, CancellationToken ct = default);
    Task<Result<PartyDetail>> ReactivateAsync(Guid id, CancellationToken ct = default);

    // ---- Sub-resources (plan §6 هـ endpoints: roles / identifiers / contacts) ----
    Task<Result<PartyDetail>> AddRoleAsync(Guid id, AddRoleRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> RemoveRoleAsync(Guid id, Guid roleId, CancellationToken ct = default);
    Task<Result<PartyDetail>> AddIdentifierAsync(Guid id, CreateIdentifierRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> UpdateIdentifierAsync(Guid id, Guid identifierId, UpdateIdentifierRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> AddContactAsync(Guid id, CreateContactRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> UpdateContactAsync(Guid id, Guid contactId, UpdateContactRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> DeactivateContactAsync(Guid id, Guid contactId, CancellationToken ct = default);
}
