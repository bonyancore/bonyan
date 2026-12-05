using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Domain.SiteRequests;

namespace Construction.Planning.Core.Application.SiteRequests;

/// <summary>Maps a confirmed request to the shared Procurement event contract.</summary>
public static class SiteRequestEventMapper
{
    public static SiteRequestConfirmedV1 ToConfirmedEvent(
        SiteRequest request, string budgetStatus, bool overBudgetAcknowledged)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Status != "confirmed" || request.ConfirmedBy is null)
            throw new InvalidOperationException("Only confirmed requests may be published.");
        if (budgetStatus is not ("ok" or "warning" or "over" or "unknown"))
            throw new ArgumentOutOfRangeException(nameof(budgetStatus));
        if (budgetStatus == "over" && !overBudgetAcknowledged)
            throw new InvalidOperationException("An over-budget request requires acknowledgement.");
        var lines = request.Lines.Where(line => line.Quantity > 0).OrderBy(line => line.LineNo)
            .Select(line => new ConfirmedSiteRequestLineV1(
                line.Id, line.LineNo, line.CostCodeId, line.MaterialId, line.ItemDescription,
                null, line.Quantity, line.UnitCode, line.NeededByDate,
                line.EstimatedUnitPrice, []))
            .ToArray();
        return new SiteRequestConfirmedV1(request.Id, request.RequestNo, request.RequestType,
            request.WorkPackageId, request.Currency, request.ActivityId, request.ZoneId,
            request.NeededByDate, request.Priority, request.RequestedBy, request.ConfirmedBy.Value,
            budgetStatus, overBudgetAcknowledged, request.Notes, lines);
    }
}
