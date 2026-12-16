using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class PayableRepository(CashDbContext db) : IPayableRepository
{
    public Task<Payable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default) =>
        db.Payables.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct);

    public Task<Payable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default) =>
        db.Payables.FirstOrDefaultAsync(
            p => p.TenantId == tenantId && p.SourceId == sourceId && p.SourceType == sourceType, ct);

    public async Task AddAsync(Payable payable, CancellationToken ct = default)
    {
        db.Payables.Add(payable);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Payable payable, CancellationToken ct = default)
    {
        db.Payables.Update(payable);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Payable payable, CancellationToken ct = default)
    {
        db.Payables.Remove(payable);
        await db.SaveChangesAsync(ct);
    }
}
