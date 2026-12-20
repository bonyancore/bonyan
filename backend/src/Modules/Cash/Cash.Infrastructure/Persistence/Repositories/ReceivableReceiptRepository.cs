using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class ReceivableReceiptRepository(CashDbContext db) : IReceivableReceiptRepository
{
    public async Task AddAsync(ReceivableReceipt receipt, CancellationToken ct = default)
    {
        db.ReceivableReceipts.Add(receipt);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ReceivableReceipt>> ListAsync(
        Guid tenantId, Guid receivableId, CancellationToken ct = default) =>
        await db.ReceivableReceipts
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ReceivableId == receivableId)
            .OrderBy(r => r.OccurredAt).ThenBy(r => r.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
}
