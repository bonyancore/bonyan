using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;

namespace Construction.Core.Infrastructure.Adapters;

/// <summary>Spec 02 §7.5: <c>POST /materials:import</c> hands the file to the Platform import pipeline.</summary>
internal sealed class MaterialImportStarter(IImportService imports) : IMaterialImportStarter
{
    private const string MaterialImportType = "core.materials";

    public Task<Result<MaterialImportStarted>> StartAsync(
        Stream file,
        string fileName,
        string? contentType,
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        Started(imports.CreateAsync(
            new CreateImportRequest(MaterialImportType, null, null, "materials:import", null),
            file, fileName, contentType, actorId, cancellationToken), cancellationToken);

    private static async Task<Result<MaterialImportStarted>> Started(
        Task<Result<ImportBatchDto>> pending, CancellationToken cancellationToken)
    {
        var result = await pending.ConfigureAwait(false);
        return result.IsSuccess
            ? Result.Success(new MaterialImportStarted(result.Value.Id, result.Value.Number, result.Value.Status))
            : Result.Failure<MaterialImportStarted>(result.Error);
    }
}
