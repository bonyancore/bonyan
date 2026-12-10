using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Core;

internal sealed class CorePlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers,
    IProjectMembershipService membership) : ICorePlatformGateway
{
    public async Task<string> AllocatePartyNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var number = await numbers.AllocateAsync(
            connection, transaction,
            new NumberRequest("PTY", EntityType: "core.party", EntityId: recordId),
            cancellationToken).ConfigureAwait(false);
        return number.Number;
    }

    public async Task<string> AllocateMaterialNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var number = await numbers.AllocateAsync(
            connection, transaction,
            new NumberRequest("MAT", EntityType: "core.material", EntityId: recordId),
            cancellationToken).ConfigureAwait(false);
        return number.Number;
    }

    public async Task<string> AllocateProjectNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var number = await numbers.AllocateAsync(
            connection,
            transaction,
            new NumberRequest("PRJ", EntityType: ICorePlatformGateway.RecordType, EntityId: recordId),
            cancellationToken).ConfigureAwait(false);
        return number.Number;
    }

    public async Task<Result> EnsureProjectCreatorMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || projectId == Guid.Empty)
        {
            return Result.Success();
        }

        var result = await membership.AddMemberAsync(
            tenantId,
            projectId,
            actorId,
            new AddProjectMemberRequest(actorId, ["project_manager"]),
            cancellationToken).ConfigureAwait(false);

        return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
    }
}
