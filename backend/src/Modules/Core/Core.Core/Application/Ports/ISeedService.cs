using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface ISeedService
{
    /// <summary>BR-COR-30: inserts what is missing, refreshes uncustomised rows, never deletes.</summary>
    Task<Result<IReadOnlyList<SeedRunResult>>> RunAsync(
        Guid actorId, string? seedName = null, CancellationToken ct = default);
}
