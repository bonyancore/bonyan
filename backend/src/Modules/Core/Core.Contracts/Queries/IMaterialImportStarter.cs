using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>The import batch Platform created for a material file (Spec 02 §7.5: POST /materials:import).</summary>
public sealed record MaterialImportStarted(Guid ImportId, string Number, string Status);

/// <summary>Starts a material import through the Platform import pipeline (PLT-E9).</summary>
public interface IMaterialImportStarter
{
    Task<Result<MaterialImportStarted>> StartAsync(
        Stream file,
        string fileName,
        string? contentType,
        Guid actorId,
        CancellationToken cancellationToken = default);
}
