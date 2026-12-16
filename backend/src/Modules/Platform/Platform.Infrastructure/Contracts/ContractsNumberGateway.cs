using System.Data.Common;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Contracts;

internal sealed class ContractsNumberGateway(INumberSeriesStore series, INumberAllocator numbers)
    : IContractsNumberGateway
{
    public const string SeriesCode = "CT";

    public async Task<string> AllocateContractNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid contractId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (contractId == Guid.Empty)
        {
            throw new ArgumentException("Contract ID is required.", nameof(contractId));
        }

        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = await numbers.AllocateAsync(
                connection,
                transaction,
                new NumberRequest(SeriesCode, EntityType: "contracts.contract", EntityId: contractId),
                cancellationToken)
            .ConfigureAwait(false);

        return result.Number;
    }
}
