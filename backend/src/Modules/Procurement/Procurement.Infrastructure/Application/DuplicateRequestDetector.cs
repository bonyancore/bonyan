using Construction.Planning.Contracts.Events;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Application;

internal static class DuplicateRequestDetector
{
    private const int DefaultWindowDays = 7;

    public static async Task<Guid?> FindDuplicateLineIdAsync(
        ProcurementDbContext db,
        ConfirmedSiteRequestLineV1 incoming,
        Guid workPackageId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var cutoff = occurredAt.UtcDateTime.AddDays(-DefaultWindowDays);
        var candidates = await db.PurchaseRequestLines
            .AsNoTracking()
            .Where(line => line.WorkPackageId == workPackageId &&
                           line.CreatedAt >= cutoff &&
                           line.Status != PurchaseRequestItemStatus.Cancelled)
            .Select(line => new
            {
                line.Id,
                line.MaterialId,
                line.Description,
                Quantity = line.RequestedQuantity.Amount,
                Unit = line.RequestedQuantity.Unit,
                line.CreatedAt
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(candidate => Matches(
                candidate.MaterialId, candidate.Description, candidate.Quantity, candidate.Unit,
                incoming.MaterialId, incoming.ItemDescription ?? incoming.Specification,
                incoming.Quantity, incoming.UnitCode))
            .OrderByDescending(candidate => candidate.CreatedAt)
            .Select(candidate => (Guid?)candidate.Id)
            .FirstOrDefault();
    }

    public static Guid? FindDuplicateLineId(
        IEnumerable<PurchaseRequestItem> candidates,
        ConfirmedSiteRequestLineV1 incoming,
        Guid workPackageId)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var duplicate = candidates.FirstOrDefault(candidate =>
            candidate.WorkPackageId == workPackageId &&
            candidate.Status != PurchaseRequestItemStatus.Cancelled &&
            Matches(
                candidate.MaterialId, candidate.Description, candidate.RequestedQuantity.Amount,
                candidate.RequestedQuantity.Unit, incoming.MaterialId,
                incoming.ItemDescription ?? incoming.Specification, incoming.Quantity, incoming.UnitCode));
        return duplicate?.Id;
    }

    private static bool Matches(
        Guid? existingMaterialId,
        string existingDescription,
        decimal existingQuantity,
        string existingUnit,
        Guid? incomingMaterialId,
        string? incomingDescription,
        decimal incomingQuantity,
        string incomingUnit)
    {
        if (!string.Equals(existingUnit, incomingUnit, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var minimumQuantity = incomingQuantity * 0.9m;
        var maximumQuantity = incomingQuantity * 1.1m;
        if (existingQuantity < minimumQuantity || existingQuantity > maximumQuantity)
        {
            return false;
        }

        return incomingMaterialId is { } materialId
            ? existingMaterialId == materialId
            : existingMaterialId is null &&
              string.Equals(
                  NormalizeDescription(existingDescription),
                  NormalizeDescription(incomingDescription),
                  StringComparison.Ordinal);
    }

    private static string NormalizeDescription(string? description) =>
        string.Join(' ', (description ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();
}
