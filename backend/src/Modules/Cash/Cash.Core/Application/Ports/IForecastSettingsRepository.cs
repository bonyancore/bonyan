using Construction.Cash.Core.Domain;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>CSH-202: reads and writes per-project forecast settings (Spec 10 BR-CSH-06).</summary>
public interface IForecastSettingsRepository
{
    Task<ForecastSetting?> GetAsync(Guid tenantId, Guid projectId, CancellationToken ct = default);

    Task<ForecastSetting> UpsertAsync(
        Guid tenantId,
        Guid projectId,
        decimal openingBalanceAmount,
        string currency,
        DateOnly openingBalanceDate,
        Guid actorId,
        Construction.Kernel.IClock clock,
        bool saveChanges = true,
        CancellationToken ct = default);
}
