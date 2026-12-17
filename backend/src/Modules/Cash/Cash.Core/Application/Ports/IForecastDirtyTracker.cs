namespace Construction.Cash.Core.Application.Ports;

/// <summary>
/// CSH-201: records a receivable/payable change signal for the project's forecast.
/// Implementations stage the dirty-row change on the current CashDbContext so the caller's next
/// SaveChanges commits it atomically with the business change.
/// </summary>
public interface IForecastDirtyTracker
{
    Task MarkDirtyAsync(
        Guid tenantId,
        Guid projectId,
        string reason,
        DateTimeOffset now,
        CancellationToken ct = default);
}
