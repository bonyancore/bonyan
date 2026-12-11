using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Periods;

/// <summary>
/// Reads the active tenant's <c>TimeZone</c> from the Platform schema. The period month is decided in
/// that zone, so a posting near midnight lands in the month the tenant actually sees.
/// </summary>
/// <remarks>
/// Cost does not reference <c>Platform.Infrastructure</c> (module boundaries: a module talks to another
/// only through <c>*.Contracts</c>), so this reads the tenant row with a parameterised query on the
/// Cost context's own connection rather than taking a dependency on Platform's DbContext.
/// </remarks>
internal sealed class PlatformTenantTimeZone(
    CostDbContext db,
    ITenantContext tenantContext) : ITenantTimeZone
{
    private const string DefaultTimeZone = "Africa/Cairo";

    public async Task<string> GetTimeZoneIdAsync(CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
        {
            return DefaultTimeZone;
        }

        var tenantId = tenantContext.Current.Value;

        // Parameterised: the tenant id is never interpolated into the SQL text.
        var rows = await db.Database
            .SqlQuery<string>($"""
                SELECT time_zone AS "Value"
                FROM platform.tenants
                WHERE id = {tenantId}
                """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var timeZone = rows.FirstOrDefault();

        return string.IsNullOrWhiteSpace(timeZone) ? DefaultTimeZone : timeZone;
    }
}
