using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Planning.Contracts.Events;
using Construction.Platform.Contracts;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

internal sealed class SiteRequestConfirmedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<SiteRequestConfirmedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "procurement";

    public override string ConsumerName => "procurement.site_request_confirmed";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SiteRequestConfirmedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var siteRequest = envelope.Payload;
        if (siteRequest.SiteRequestId == Guid.Empty || siteRequest.WorkPackageId == Guid.Empty ||
            siteRequest.Lines is null || siteRequest.Lines.Count == 0)
        {
            throw new InvalidOperationException("A confirmed site-request event must include its identity, work package, and lines.");
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        var platform = scope.ServiceProvider.GetRequiredService<IProcurementPlatformGateway>();
        await ProcurementConsumerDbContext.AttachToTransactionAsync(
            db, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await db.PurchaseRequests.AnyAsync(
            request => request.SiteRequestId == siteRequest.SiteRequestId,
            cancellationToken).ConfigureAwait(false);
        if (existing)
        {
            return;
        }

        var workPackage = await db.WorkPackages.SingleOrDefaultAsync(
            item => item.WorkPackageId == siteRequest.WorkPackageId,
            cancellationToken).ConfigureAwait(false);
        if (workPackage is null)
        {
            throw new InvalidOperationException(
                $"Procurement has not received Core work package '{siteRequest.WorkPackageId}' yet.");
        }

        var requestId = Guid.CreateVersion7();
        var prNumber = await platform.AllocatePurchaseRequestNumberAsync(
            context.DbConnection!, context.DbTransaction!, requestId, cancellationToken).ConfigureAwait(false);
        var request = PurchaseRequest.CreateFromSiteRequest(
            requestId,
            new TenantId(envelope.TenantId),
            workPackage.ProjectId,
            prNumber,
            siteRequest.SiteRequestId,
            siteRequest.RequestedBy,
            siteRequest.ConfirmedBy,
            siteRequest.Currency,
            siteRequest.Priority,
            siteRequest.Notes,
            MapBudgetResult(siteRequest.BudgetStatus, siteRequest.OverBudgetAcknowledged));

        foreach (var line in siteRequest.Lines.OrderBy(line => line.LineNo))
        {
            var description = GetDescription(line);
            var item = PurchaseRequestItem.CreateFromSiteRequest(
                line.LineId,
                line.MaterialId,
                description,
                new Quantity(line.Quantity, line.UnitCode),
                siteRequest.WorkPackageId,
                line.CostCodeId,
                line.NeededByDate,
                line.EstimatedUnitPrice ?? 0m,
                siteRequest.ZoneId);

            var duplicateId = await DuplicateRequestDetector.FindDuplicateLineIdAsync(
                db, line, siteRequest.WorkPackageId, envelope.OccurredAt, cancellationToken).ConfigureAwait(false);
            duplicateId ??= DuplicateRequestDetector.FindDuplicateLineId(request.Items, line, siteRequest.WorkPackageId);
            request.AddItem(item);
            if (duplicateId is { } existingLineId)
            {
                request.FlagItemAsDuplicate(line.LineId, existingLineId);
            }
        }

        db.PurchaseRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static BudgetReviewResult MapBudgetResult(string status, bool overBudgetAcknowledged) => status switch
    {
        "ok" => BudgetReviewResult.WithinBudget,
        "warning" => BudgetReviewResult.SoftOverrun,
        "over" when overBudgetAcknowledged => BudgetReviewResult.SoftOverrun,
        "over" => BudgetReviewResult.HardBlock,
        "unknown" => BudgetReviewResult.NotChecked,
        _ => throw new InvalidOperationException($"Unknown Planning budget status '{status}'.")
    };

    private static string GetDescription(ConfirmedSiteRequestLineV1 line)
    {
        if (!string.IsNullOrWhiteSpace(line.ItemDescription))
        {
            return line.ItemDescription.Trim();
        }

        if (!string.IsNullOrWhiteSpace(line.Specification))
        {
            return line.Specification.Trim();
        }

        return line.MaterialId is { } materialId
            ? $"Material {materialId:D}"
            : throw new InvalidOperationException($"Site-request line '{line.LineId}' has no item description.");
    }
}
