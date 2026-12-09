using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// Platform side of the procurement documents: number allocation from the tenant's series rows and
/// approval instances of the documented record types. Both run in the caller's transaction.
/// </summary>
internal sealed class ProcurementPlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers,
    PostgresApprovalService approvals) : IProcurementPlatformGateway
{
    public Task<string> AllocatePurchaseRequestNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default) =>
        AllocateDocumentNumberAsync(
            connection, transaction, "PR", ProcurementApprovalRecordTypes.PurchaseRequest, recordId, cancellationToken);

    public Task<Result<Guid>> RequestPurchaseApprovalAsync(
        DbConnection connection, DbTransaction transaction, Guid actorId, Guid requestId,
        Guid projectId, decimal amount, string currency, CancellationToken cancellationToken = default) =>
        RequestDocumentApprovalAsync(
            connection, transaction, ProcurementApprovalRecordTypes.PurchaseRequest, actorId, requestId,
            projectId, amount, currency, cancellationToken);

    public async Task<string> AllocateDocumentNumberAsync(
        DbConnection connection, DbTransaction transaction, string seriesCode, string recordType,
        Guid recordId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(seriesCode) || !ProcurementApprovalRecordTypes.IsKnown(recordType))
        {
            throw new ArgumentException(
                $"A known procurement record type and a series code are required; got '{recordType}' / '{seriesCode}'.",
                nameof(recordType));
        }

        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var number = await numbers.AllocateAsync(connection, transaction,
            new NumberRequest(seriesCode, EntityType: recordType, EntityId: recordId),
            cancellationToken).ConfigureAwait(false);
        return number.Number;
    }

    public async Task<Result<Guid>> RequestDocumentApprovalAsync(
        DbConnection connection, DbTransaction transaction, string recordType, Guid actorId,
        Guid recordId, Guid projectId, decimal amount, string currency,
        CancellationToken cancellationToken = default)
    {
        if (!ProcurementApprovalRecordTypes.IsKnown(recordType))
        {
            return Result.Failure<Guid>(Error.Validation(
                "platform.unknown_record_type",
                $"'{recordType}' is not a procurement approval record type."));
        }

        var request = new CreateApprovalRequestRequest(
            recordType, recordId, projectId, amount, currency, null, null, null);
        var result = await approvals.RequestInTransactionAsync(
            connection, transaction, request, actorId, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Success(result.Value.Id) : Result.Failure<Guid>(result.Error);
    }
}
