using System.Data.Common;
using Construction.Kernel;

namespace Construction.Platform.Contracts;

/// <summary>
/// Enlists Platform numbering writes in the Core module's open,
/// tenant-scoped transaction. The caller owns commit and rollback.
/// </summary>
public interface ICorePlatformGateway
{
    const string RecordType = "core.project";

    Task<string> AllocatePartyNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default);

    Task<string> AllocateMaterialNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default);

    Task<string> AllocateProjectNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureProjectCreatorMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success());
}