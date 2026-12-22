using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Contracts records referenced by Platform tasks.</summary>
internal sealed class ContractsTaskSourceTitleProvider(ContractsDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("contracts.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var tenant = new TenantId(tenantId);

        var contractIds = Ids(refs, "contracts.contract");
        if (contractIds.Length > 0)
        {
            var rows = await db.Contracts.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && contractIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ContractNumber, x.Title }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("contracts.contract", row.Id)] =
                    new TaskSourceTitle(row.ContractNumber, row.Title);
            }
        }

        var variationIds = Ids(refs, "contracts.variation");
        if (variationIds.Length > 0)
        {
            var rows = await db.VariationOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && variationIds.Contains(x.Id))
                .Select(x => new { x.Id, x.VariationNumber, x.Title }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("contracts.variation", row.Id)] =
                    new TaskSourceTitle(row.VariationNumber, row.Title);
            }
        }

        var paIds = Ids(refs, "contracts.payment_application");
        if (paIds.Length > 0)
        {
            var rows = await db.PaymentApplications.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && paIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ApplicationNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("contracts.payment_application", row.Id)] =
                    new TaskSourceTitle(row.ApplicationNumber, $"Payment application {row.ApplicationNumber}");
            }
        }

        var guaranteeIds = Ids(refs, "contracts.guarantee");
        if (guaranteeIds.Length > 0)
        {
            var rows = await db.Guarantees.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && guaranteeIds.Contains(x.Id))
                .Select(x => new { x.Id, x.GuaranteeNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("contracts.guarantee", row.Id)] =
                    new TaskSourceTitle(row.GuaranteeNumber, $"Guarantee {row.GuaranteeNumber}");
            }
        }

        return result;
    }

    private static Guid[] Ids(IReadOnlyCollection<TaskSourceRef> refs, string entityType) =>
        refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
}
