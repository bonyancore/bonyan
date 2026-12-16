using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class ForecastSettingsRepository(CashDbContext db) : IForecastSettingsRepository
{
    public Task<ForecastSetting?> GetAsync(Guid tenantId, Guid projectId, CancellationToken ct = default) =>
        db.ForecastSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ProjectId == projectId, ct);

    public async Task<ForecastSetting> UpsertAsync(
        Guid tenantId,
        Guid projectId,
        decimal openingBalanceAmount,
        string currency,
        DateOnly openingBalanceDate,
        Guid actorId,
        IClock clock,
        bool saveChanges = true,
        CancellationToken ct = default)
    {
        var setting = await GetAsync(tenantId, projectId, ct).ConfigureAwait(false);
        if (setting is null)
        {
            setting = ForecastSetting.Create(
                tenantId, projectId, openingBalanceAmount, currency, openingBalanceDate, actorId, clock);
            db.ForecastSettings.Add(setting);
        }
        else
        {
            setting.SetOpeningBalance(openingBalanceAmount, currency, openingBalanceDate, actorId, clock);
            db.ForecastSettings.Update(setting);
        }

        if (saveChanges)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return setting;
    }
}
