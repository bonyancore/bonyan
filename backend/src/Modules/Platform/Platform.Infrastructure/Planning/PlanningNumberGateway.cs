using System.Data.Common;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.NumberSeries;

namespace Construction.Platform.Infrastructure.Planning;

internal sealed class PlanningNumberGateway(INumberSeriesStore series, INumberAllocator numbers)
    : IPlanningNumberGateway
{
    public async Task<string> AllocateAsync(DbConnection connection, DbTransaction transaction,
        string seriesCode, Guid recordId, CancellationToken cancellationToken = default)
    {
        var entityType = seriesCode switch
        {
            "PLN_PE" => "planning.progress_entry",
            "PLN_SR" => "planning.site_request",
            "PLN_DR" => "planning.daily_report",
            "PLN_BL" => "planning.baseline",
            _ => throw new ArgumentOutOfRangeException(nameof(seriesCode))
        };
        if (recordId == Guid.Empty) throw new ArgumentException("Record ID is required.", nameof(recordId));
        await series.EnsureDefaultsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = await numbers.AllocateAsync(connection, transaction,
            new NumberRequest(seriesCode, EntityType: entityType, EntityId: recordId), cancellationToken)
            .ConfigureAwait(false);
        return result.Number;
    }
}
