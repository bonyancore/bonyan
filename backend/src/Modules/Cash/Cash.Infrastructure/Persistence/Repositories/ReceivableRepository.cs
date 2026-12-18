using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class ReceivableRepository(CashDbContext db) : IReceivableRepository
{
    public Task<Receivable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default) =>
        db.Receivables.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == tenantId, ct);

    public Task<Receivable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default) =>
        db.Receivables.FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.SourceId == sourceId && r.SourceType == sourceType, ct);

    public async Task AddAsync(Receivable receivable, CancellationToken ct = default)
    {
        db.Receivables.Add(receivable);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Receivable receivable, CancellationToken ct = default)
    {
        db.Receivables.Update(receivable);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Receivable receivable, CancellationToken ct = default)
    {
        db.Receivables.Remove(receivable);
        await db.SaveChangesAsync(ct);
    }
}
