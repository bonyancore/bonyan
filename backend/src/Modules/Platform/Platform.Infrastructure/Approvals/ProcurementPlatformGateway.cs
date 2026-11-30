using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Approvals;

internal sealed class ProcurementPlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers,
    PostgresApprovalService approvals) : IProcurementPlatformGateway
{
    public async Task<string> AllocatePurchaseRequestNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default)
    {
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var number = await numbers.AllocateAsync(connection, transaction,
            new NumberRequest("PR", EntityType: IProcurementPlatformGateway.RecordType, EntityId: recordId),
            cancellationToken).ConfigureAwait(false);
        return number.Number;
    }

    public async Task<Result<Guid>> RequestPurchaseApprovalAsync(
        DbConnection connection, DbTransaction transaction, Guid actorId, Guid requestId,
        Guid projectId, decimal amount, string currency, CancellationToken cancellationToken = default)
    {
        var request = new CreateApprovalRequestRequest(
            IProcurementPlatformGateway.RecordType, requestId, projectId, amount, currency, null, null, null);
        var result = await approvals.RequestInTransactionAsync(
            connection, transaction, request, actorId, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Success(result.Value.Id) : Result.Failure<Guid>(result.Error);
    }
}
