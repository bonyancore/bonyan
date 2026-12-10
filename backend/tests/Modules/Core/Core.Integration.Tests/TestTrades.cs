using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core.Integration.Tests;

/// <summary>A work package needs an existing, enabled trade, so tests store one first.</summary>
internal static class TestTrades
{
    private const string UnitCode = "tt_unit";

    public static async Task<Guid> AddAsync(CoreDbContext db, TenantId tenant, string? code = null)
    {
        var now = DateTime.UtcNow;
        if (!await db.Units.AnyAsync(u => u.Code == UnitCode))
        {
            var unit = Unit.Create(Guid.NewGuid(), tenant, UnitCode, "وحدة", "Unit", UnitDimensions.Mass, sortOrder: 1);
            unit.CreatedAt = now;
            unit.UpdatedAt = now;
            db.Units.Add(unit);
        }

        var trade = Trade.Create(
            Guid.CreateVersion7(), tenant, code ?? $"T{Guid.NewGuid():N}"[..8], "حرفة", "Trade", UnitCode,
            ProgressMethod.Quantity, sortOrder: 1);
        trade.CreatedAt = now;
        trade.UpdatedAt = now;
        db.Trades.Add(trade);
        await db.SaveChangesAsync();
        return trade.Id;
    }

    public static async Task<Guid> AddAsync(IServiceProvider services, Guid tenantId, string? code = null)
    {
        var tenant = TenantId.From(tenantId);
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        return await AddAsync(scope.ServiceProvider.GetRequiredService<CoreDbContext>(), tenant, code);
    }
}
