using Construction.Cash.Contracts.Dtos;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>
/// Generates probability-weighted cash forecasts from receivables and payables.
/// Spec 10 §3: 13-week rolling window, shortfall = closing &lt; floor_amount.
/// GetForecast* is strictly read-only. RefreshForecastAsync computes the forecast and writes the
/// <c>cash.forecast.refreshed.v1</c> / <c>cash.shortfall.detected.v1</c> outbox rows atomically.
/// </summary>
public interface ICashForecastService
{
    Task<CashForecastView> GetForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default);

    Task<CashForecastView> RefreshForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default);

    /// <summary>
    /// CSH-202 debounced dirty refresh: inside the same transaction and advisory lock, recomputes
    /// and publishes only when the dirty marker still has <paramref name="expectedDirtyVersion"/>,
    /// is due (<c>DirtySince &lt;= dueBefore</c>), then removes the marker. Returns false when the
    /// work is skipped so repeated or concurrent runs do not publish duplicate events.
    /// </summary>
    Task<bool> RefreshDirtyForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        DateTimeOffset dueBefore,
        long expectedDirtyVersion,
        CancellationToken ct = default);

    Task<ConsolidatedForecastView> GetConsolidatedForecastAsync(
        Guid tenantId,
        IReadOnlyList<Guid> projectIds,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default);
}
