using Construction.Core.Contracts.Dtos;
namespace Construction.Core.Contracts.Queries;
public interface IPartyDirectory { Task<PartyDirectoryItem?> FindAsync(Guid id, CancellationToken ct = default); }
