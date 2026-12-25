using Construction.Cost.Core.Application;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Persistence;

internal sealed class CostProjectScopeReader(CostDbContext db) : ICostProjectScopeReader
{
    public Task<Guid?> GetBudgetProjectIdAsync(Guid budgetId, CancellationToken cancellationToken = default) =>
        db.Budgets.AsNoTracking()
            .Where(b => b.Id == budgetId)
            .Select(b => (Guid?)b.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetPeriodProjectIdAsync(Guid periodId, CancellationToken cancellationToken = default) =>
        db.Periods.AsNoTracking()
            .Where(p => p.Id == periodId)
            .Select(p => (Guid?)p.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetEarnedValueSnapshotProjectIdAsync(Guid snapshotId, CancellationToken cancellationToken = default) =>
        db.EarnedValueSnapshots.AsNoTracking()
            .Where(s => s.Id == snapshotId)
            .Select(s => (Guid?)s.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetLedgerEntryProjectIdAsync(Guid entryId, CancellationToken cancellationToken = default) =>
        db.Entries.AsNoTracking()
            .Where(e => e.Id == entryId)
            .Select(e => (Guid?)e.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetPostingSuspenseProjectIdAsync(Guid suspenseId, CancellationToken cancellationToken = default) =>
        db.PostingSuspenses.AsNoTracking()
            .Where(s => s.Id == suspenseId)
            .Select(s => (Guid?)s.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);
}
