using Construction.Core.Contracts;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.References;

/// <summary>
/// Answers reference questions from the Core schema: a work package counts only while it is active,
/// a cost code only while it is active and postable. The query is tenant-filtered like every other
/// Core read.
/// </summary>
internal sealed class BudgetReferenceReader(CoreDbContext db) : IBudgetReferenceReader
{
    public async Task<BudgetReferenceSnapshot> ReadAsync(
        IReadOnlyCollection<Guid> workPackageIds,
        IReadOnlyCollection<Guid> costCodeIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workPackageIds);
        ArgumentNullException.ThrowIfNull(costCodeIds);

        var workPackages = workPackageIds.Count == 0
            ? new HashSet<Guid>()
            : (await db.WorkPackages
                .AsNoTracking()
                .Where(workPackage =>
                    workPackageIds.Contains(workPackage.Id)
                    && workPackage.Status == WorkPackageStatus.Active)
                .Select(workPackage => workPackage.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .ToHashSet();

        var costCodes = costCodeIds.Count == 0
            ? new HashSet<Guid>()
            : (await db.CostCodes
                .AsNoTracking()
                .Where(costCode =>
                    costCodeIds.Contains(costCode.Id)
                    && costCode.IsActive
                    && costCode.IsPostable)
                .Select(costCode => costCode.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .ToHashSet();

        return new BudgetReferenceSnapshot(workPackages, costCodes);
    }
}
