namespace Construction.Cash.Core.Application.Ports;

/// <summary>CSH-202: a project forecast change waiting for its debounce window to pass.</summary>
public sealed record ForecastDirtyItem(
    Guid ProjectId,
    DateTimeOffset DirtySince,
    string Reason,
    long Version);

/// <summary>
/// CSH-202: reads dirty forecast markers that are due for refresh, ordered by
/// <see cref="ForecastDirtyItem.DirtySince"/> then project id for keyset pagination.
/// </summary>
public interface IForecastDirtyRepository
{
    Task<IReadOnlyList<ForecastDirtyItem>> GetDueAsync(
        Guid tenantId,
        DateTimeOffset dueBefore,
        DateTimeOffset? afterDirtySince,
        Guid? afterProjectId,
        int take,
        CancellationToken ct = default);
}
