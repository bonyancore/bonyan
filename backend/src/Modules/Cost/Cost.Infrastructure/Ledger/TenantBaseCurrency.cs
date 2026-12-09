using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Ledger;

/// <summary>
/// Reads the tenant's base currency from the platform tenant row (CST-202). It is one column read, kept
/// behind <see cref="ITenantBaseCurrency"/> so the ledger rules never take a dependency on another
/// module's persistence, and Round 3 can swap in the Platform contract with no change to Cost.
/// </summary>
internal sealed class TenantBaseCurrency(
    CostDbContext db,
    ITenantContext tenantContext) : ITenantBaseCurrency
{
    public async Task<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
        {
            return null;
        }

        var tenantId = tenantContext.Current.Value;

        return await db.Database
            .SqlQuery<string>($"""
                SELECT base_currency AS "Value"
                FROM platform.tenants
                WHERE id = {tenantId}
                """)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
