using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// Sums the quantities that open purchase orders already commit against purchase-request lines.
/// Draft, pending-approval, approved, issued and closed orders all reserve their quantity; cancelled
/// orders release it. The open version of each order (pending amendment when present) is used.
/// </summary>
internal static class PurchaseRequestCommitments
{
    public static async Task<Dictionary<Guid, decimal>> GetCommittedQuantitiesAsync(
        ProcurementDbContext db,
        IReadOnlyCollection<Guid> lineIds,
        Guid? excludePurchaseOrderId,
        CancellationToken cancellationToken = default)
    {
        if (lineIds.Count == 0)
            return [];

        var orders = await db.PurchaseOrders
            .AsNoTracking()
            .Where(order => order.Status != PurchaseOrderStatus.Cancelled &&
                (excludePurchaseOrderId == null || order.Id != excludePurchaseOrderId) &&
                order.Versions.Any(version => version.Lines.Any(line =>
                    line.PurchaseRequestLineId.HasValue && lineIds.Contains(line.PurchaseRequestLineId.Value))))
            .Include(order => order.Versions)
                .ThenInclude(version => version.Lines)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var committed = new Dictionary<Guid, decimal>();
        foreach (var order in orders)
        {
            var version = order.PendingVersion ?? order.CurrentVersion;
            foreach (var line in version.Lines)
            {
                if (line.PurchaseRequestLineId is not Guid lineId || !lineIds.Contains(lineId))
                    continue;
                committed[lineId] = committed.GetValueOrDefault(lineId) + line.Quantity;
            }
        }

        return committed;
    }
}
