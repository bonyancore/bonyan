using System.Data.Common;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Core;

internal sealed class CorePlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers) : ICorePlatformGateway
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
}
