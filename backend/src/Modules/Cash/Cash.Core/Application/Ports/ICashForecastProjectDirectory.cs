namespace Construction.Cash.Core.Application.Ports;

/// <summary>
/// CSH-202: reads the project ids that currently have open receivables or payables for a tenant.
/// Kept as a port so the scheduled refresh job can page through projects and be tested in isolation.
/// </summary>
public interface ICashForecastProjectDirectory
{
    Task<IReadOnlyList<Guid>> GetOpenProjectIdsAsync(
        Guid tenantId, int skip, int take, CancellationToken ct = default);
}
