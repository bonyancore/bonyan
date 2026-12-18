using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.Payments;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Portfolio;

internal sealed class ProcurementPortfolioQuery(ProcurementDbContext db) : IProcurementPortfolioQuery
{
    public async Task<IReadOnlyList<ProjectProcurementSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
            return [];

        var idSet = projectIds.ToHashSet();

        var pendingRequests = await db.PurchaseRequests.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && x.Status == PurchaseRequestStatus.Submitted)
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var pendingOrders = await db.PurchaseOrders.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId)
                && (x.Status == PurchaseOrderStatus.PendingApproval || x.Status == PurchaseOrderStatus.Approved))
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var pendingReceipts = await db.GoodsReceipts.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && x.Status == GoodsReceiptStatus.Draft)
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var invoiceExceptions = await db.SupplierInvoices.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId)
                && (x.Status == SupplierInvoiceStatus.RequiresReview || x.Status == SupplierInvoiceStatus.Disputed))
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var pendingBatches = await db.PaymentBatches.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId)
                && (x.Status == PaymentBatchStatus.PendingApproval
                    || x.Status == PaymentBatchStatus.Approved
                    || x.Status == PaymentBatchStatus.Released))
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Overdue deliveries: issued POs with at least one receipt-required line past its needed-by date
        // that has not been fully received.
        var overdueLines = await (
            from line in db.PurchaseOrderLines.AsNoTracking()
            join version in db.PurchaseOrderVersions.AsNoTracking() on line.PurchaseOrderVersionId equals version.Id
            join po in db.PurchaseOrders.AsNoTracking() on version.PurchaseOrderId equals po.Id
            where idSet.Contains(po.ProjectId)
                && po.Status == PurchaseOrderStatus.Issued
                && version.VersionNo == po.CurrentVersionNo
                && line.ReceiptRequired
                && line.NeededByDate < asOf
            select new { po.ProjectId, po.Id, LineId = line.Id, OrderedQty = line.Quantity })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var receivedByLine = new Dictionary<Guid, decimal>();
        if (overdueLines.Count > 0)
        {
            var lineIds = overdueLines.Select(x => x.LineId).ToHashSet();
            var receiptRows = await db.GoodsReceiptLines.AsNoTracking()
                .Where(x => lineIds.Contains(x.PurchaseOrderLineId))
                .Join(db.GoodsReceipts.AsNoTracking(),
                    rl => rl.GoodsReceiptId,
                    gr => gr.Id,
                    (rl, gr) => new { rl.PurchaseOrderLineId, rl.AcceptedQty, gr.Status })
                .Where(x => x.Status == GoodsReceiptStatus.Posted)
                .GroupBy(x => x.PurchaseOrderLineId)
                .Select(g => new { LineId = g.Key, ReceivedQty = g.Sum(x => x.AcceptedQty) })
                .ToListAsync(ct)
                .ConfigureAwait(false);

            foreach (var row in receiptRows)
                receivedByLine[row.LineId] = row.ReceivedQty;
        }

        var overduePoIds = overdueLines
            .Where(x => receivedByLine.GetValueOrDefault(x.LineId) < x.OrderedQty)
            .Select(x => x.Id)
            .ToHashSet();

        var overdueByProject = overdueLines
            .Where(x => overduePoIds.Contains(x.Id))
            .GroupBy(x => x.ProjectId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).Distinct().Count());

        var requestsDict = pendingRequests.ToDictionary(x => x.ProjectId, x => x.Count);
        var ordersDict = pendingOrders.ToDictionary(x => x.ProjectId, x => x.Count);
        var receiptsDict = pendingReceipts.ToDictionary(x => x.ProjectId, x => x.Count);
        var invoicesDict = invoiceExceptions.ToDictionary(x => x.ProjectId, x => x.Count);
        var batchesDict = pendingBatches.ToDictionary(x => x.ProjectId, x => x.Count);

        var result = new List<ProjectProcurementSummary>();
        foreach (var projectId in idSet)
        {
            var hasAny =
                requestsDict.ContainsKey(projectId) ||
                ordersDict.ContainsKey(projectId) ||
                receiptsDict.ContainsKey(projectId) ||
                invoicesDict.ContainsKey(projectId) ||
                batchesDict.ContainsKey(projectId) ||
                overdueByProject.ContainsKey(projectId);

            if (!hasAny)
                continue;

            result.Add(new ProjectProcurementSummary(
                projectId,
                requestsDict.GetValueOrDefault(projectId),
                ordersDict.GetValueOrDefault(projectId),
                receiptsDict.GetValueOrDefault(projectId),
                overdueByProject.GetValueOrDefault(projectId),
                invoicesDict.GetValueOrDefault(projectId),
                batchesDict.GetValueOrDefault(projectId)));
        }

        return result;
    }
}