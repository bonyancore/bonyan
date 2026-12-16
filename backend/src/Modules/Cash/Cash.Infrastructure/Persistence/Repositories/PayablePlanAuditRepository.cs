using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class PayablePlanAuditRepository(CashDbContext db) : IPayablePlanAuditRepository
{
    public async Task RecordAsync(PayablePlanAudit audit, CancellationToken ct = default)
    {
        db.PayablePlanAudits.Add(audit);
        await Task.CompletedTask.ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PayablePlanAudit>> ListAsync(
        Guid tenantId, Guid payableId, CancellationToken ct = default) =>
        await db.PayablePlanAudits
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.PayableId == payableId)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
}
