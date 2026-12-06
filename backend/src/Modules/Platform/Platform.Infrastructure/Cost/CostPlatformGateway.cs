using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.NumberSeries;

namespace Construction.Platform.Infrastructure.Cost;

/// <summary>
/// Platform side of the Cost gateway (CST-201). Mirrors the Procurement gateway: numbers and
/// approvals run on the caller's connection and transaction so nothing is left orphaned.
/// </summary>
internal sealed class CostPlatformGateway(
    INumberSeriesStore series,
    INumberAllocator numbers,
    PostgresApprovalService approvals) : ICostBudgetPlatformGateway
{
    public async Task<string> AllocateBudgetNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid budgetId,
        CancellationToken cancellationToken = default)
    {
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

        var number = await numbers.AllocateAsync(
            connection,
            transaction,
            new NumberRequest("BUD", EntityType: ICostBudgetPlatformGateway.RecordType, EntityId: budgetId),
            cancellationToken).ConfigureAwait(false);

        return number.Number;
    }

    public async Task<Result<Guid>> RequestBudgetApprovalAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid actorId,
        Guid budgetId,
        Guid projectId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateApprovalRequestRequest(
            ICostBudgetPlatformGateway.RecordType,
            budgetId,
            projectId,
            amount,
            currency,
            Trade: null,
            Context: null,
            RecordVersion: null);

        var result = await approvals.RequestInTransactionAsync(
            connection, transaction, request, actorId, cancellationToken).ConfigureAwait(false);

        return result.IsSuccess ? Result.Success(result.Value.Id) : Result.Failure<Guid>(result.Error);
    }
}
