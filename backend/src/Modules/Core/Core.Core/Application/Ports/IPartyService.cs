using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IPartyService
{
    Task<Result<PartySummary>> CreateAsync(Guid actor, CreatePartyRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<PartyDirectoryItem>>> ListAsync(PartySearchRequest search, CancellationToken ct = default);
    Task<Result<PartyDetail>> UpdateAsync(Guid id, Guid actor, UpdatePartyRequest request, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> ApproveAsync(Guid id, Guid actor, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> RejectAsync(Guid id, Guid actor, string reason, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> BlockAsync(Guid id, Guid actor, BlockPartyRequest request, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> UnblockAsync(Guid id, Guid actor, string reason, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> DeactivateAsync(Guid id, Guid actor, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> ReactivateAsync(Guid id, Guid actor, uint? version, CancellationToken ct = default);
    Task<Result<PartyDetail>> AddRoleAsync(Guid id, string role, CancellationToken ct = default);
    Task<Result<PartyDetail>> RemoveRoleAsync(Guid id, Guid roleId, CancellationToken ct = default);
    Task<Result<PartyDetail>> AddIdentifierAsync(Guid id, CreatePartyIdentifierRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> UpdateIdentifierAsync(Guid id, Guid identifierId, UpdatePartyIdentifierRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> RemoveIdentifierAsync(Guid id, Guid identifierId, CancellationToken ct = default);
    Task<Result<PartyDetail>> AddContactAsync(Guid id, AddPartyContactRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> UpdateContactAsync(Guid id, Guid contactId, UpdatePartyContactRequest request, CancellationToken ct = default);
    Task<Result<PartyDetail>> DeactivateContactAsync(Guid id, Guid contactId, CancellationToken ct = default);
}
