using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;
using Construction.Platform.Infrastructure.Approvals;

namespace Construction.Platform.Infrastructure.Contracts;

public sealed class ContractsPlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers,
    PostgresApprovalService approvals) : IContractsPlatformGateway
{
    public async Task<string> AllocateDocumentNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        string seriesCode,
        string recordType,
        Guid recordId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(seriesCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordType);
        if (recordId == Guid.Empty)
        {
            throw new ArgumentException("Record ID is required.", nameof(recordId));
        }

        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var allocated = await numbers.AllocateAsync(
                connection,
                transaction,
                new NumberRequest(seriesCode, ProjectId: projectId, EntityType: recordType, EntityId: recordId),
                cancellationToken)
            .ConfigureAwait(false);

        return allocated.Number;
    }

    public async Task<Result<Guid>> RequestApprovalAsync(
        DbConnection connection,
        DbTransaction transaction,
        string recordType,
        Guid actorId,
        Guid recordId,
        Guid projectId,
        decimal amount,
        string currency,
        string? recordNumber = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateApprovalRequestRequest(
            recordType,
            recordId,
            projectId,
            amount,
            currency,
            Trade: null,
            Context: null,
            RecordVersion: null,
            RecordNumber: recordNumber);

        var result = await approvals
            .RequestInTransactionAsync(connection, transaction, request, actorId, cancellationToken)
            .ConfigureAwait(false);

        return result.IsSuccess ? Result.Success(result.Value.Id) : Result.Failure<Guid>(result.Error);
    }

    public Task<ApprovalInstanceDto?> GetApprovalAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        approvals.GetAsync(instanceId, cancellationToken);

    public Task<Result<ApprovalInstanceDto>> DecideApprovalAsync(
        Guid instanceId,
        bool approve,
        string? comment,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        approvals.DecideAsync(instanceId, approve, comment, expectedRowVersion, actorId, cancellationToken);
}
