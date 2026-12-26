using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class PurchaseRequestTests
{
    private readonly TenantId _tenantId = TenantId.New();

    private PurchaseRequest NewRequest(params PurchaseRequestItem[] items)
    {
        var request = PurchaseRequest.Create(Guid.NewGuid(), _tenantId, Guid.NewGuid());
        foreach (var item in items)
            request.AddItem(item);
        return request;
    }

    private static PurchaseRequestItem NewItem(
        bool autoSourcing = false,
        SourcingRoute? route = null,
        decimal quantity = 10m,
        string unit = "EA") => PurchaseRequestItem.Create(
            Guid.NewGuid(), Guid.NewGuid(), "Material", new Quantity(quantity, unit), autoSourcing, route);

    private static PurchaseRequest Submit(PurchaseRequest request)
    {
        request.Submit();
        return request;
    }

    private static PurchaseRequest Approve(PurchaseRequest request, string? reason = null)
    {
        request.Approve(reason is null ? BudgetReviewResult.WithinBudget : BudgetReviewResult.SoftOverrun, reason);
        return request;
    }

    private static void AssertViolation(string code, Action action)
    {
        var exception = Assert.Throws<DomainRuleViolation>(action);
        Assert.Equal(code, exception.Code);
    }

    [Fact]
    public void Create_SetsDraftStatusAndTenant()
    {
        var request = NewRequest();

        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
        Assert.Equal(_tenantId, request.TenantId);
    }

    [Fact]
    public void CreateFromSiteRequest_TracksSourceAndBudgetResult()
    {
        var siteRequestId = Guid.CreateVersion7();
        var requestedBy = Guid.CreateVersion7();
        var confirmedBy = Guid.CreateVersion7();
        var projectId = Guid.CreateVersion7();

        var request = PurchaseRequest.CreateFromSiteRequest(
            Guid.CreateVersion7(), _tenantId, projectId, "PR-0412", siteRequestId,
            requestedBy, confirmedBy, "EGP", "urgent", "site request note",
            BudgetReviewResult.SoftOverrun);

        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
        Assert.Equal("site_request", request.Origin);
        Assert.Equal(siteRequestId, request.SiteRequestId);
        Assert.Equal(projectId, request.ProjectId);
        Assert.Equal(requestedBy, request.RequestedBy);
        Assert.Equal(confirmedBy, request.ConfirmedBy);
        Assert.Equal(BudgetReviewResult.SoftOverrun, request.BudgetResult);
    }

    [Fact]
    public void SubmitForApproval_RejectsHardBudgetBlock()
    {
        var request = PurchaseRequest.CreateFromSiteRequest(
            Guid.CreateVersion7(), _tenantId, Guid.CreateVersion7(), "PR-0412",
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "EGP",
            "normal", null, BudgetReviewResult.HardBlock);
        request.AddItem(PurchaseRequestItem.CreateFromSiteRequest(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15), 10m));

        AssertViolation("procurement.purchase_request_budget_hard_block", () =>
            request.SubmitForApproval(Guid.CreateVersion7(), Guid.CreateVersion7()));

        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
        Assert.Null(request.ApprovalInstanceId);
    }

    [Fact]
    public void CreateFromSiteRequestItem_AllowsMissingEstimateForDraft()
    {
        var item = PurchaseRequestItem.CreateFromSiteRequest(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15), 0m);

        Assert.Equal(PurchaseRequestItemStatus.Open, item.Status);
        Assert.Null(item.EstimatedUnitPrice);
        Assert.Null(item.EstimatedAmount);
    }

    [Fact]
    public void CreateManualItem_AllowsMissingEstimateForDraft()
    {
        var item = PurchaseRequestItem.CreateManual(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15));

        Assert.Null(item.EstimatedUnitPrice);
        Assert.Null(item.EstimatedAmount);
    }

    [Fact]
    public void SubmitForApproval_RequiresAnEstimateForEveryLine()
    {
        var request = PurchaseRequest.CreateManual(
            Guid.CreateVersion7(), _tenantId, Guid.CreateVersion7(), "PR-0413",
            Guid.CreateVersion7(), "EGP");
        request.AddItem(PurchaseRequestItem.CreateManual(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15)));

        AssertViolation("procurement.purchase_request_estimate_invalid", () =>
            request.SubmitForApproval(Guid.CreateVersion7(), Guid.CreateVersion7()));
        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
    }

    [Fact]
    public void FlagItemAsDuplicate_MarksLineAndRequest()
    {
        var item = PurchaseRequestItem.CreateManual(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15), 12m);
        var request = NewRequest(item);
        var duplicateOfLineId = Guid.CreateVersion7();

        request.FlagItemAsDuplicate(item.Id, duplicateOfLineId);

        Assert.True(request.IsDuplicate);
        Assert.True(item.IsDuplicate);
        Assert.Equal(duplicateOfLineId, item.DuplicateOfItemId);
    }

    [Fact]
    public void AddItem_AfterSubmission_IsRejected()
    {
        var request = NewRequest(NewItem());
        request.Submit();

        AssertViolation("procurement.purchase_request_invalid_transition", () => request.AddItem(NewItem()));
    }

    [Fact]
    public void Submit_WithoutItems_IsRejected()
    {
        var request = NewRequest();

        AssertViolation("procurement.purchase_request_no_items", request.Submit);
        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
    }

    [Fact]
    public void Submit_WithItems_MovesToSubmitted()
    {
        var request = NewRequest(NewItem());

        request.Submit();

        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
        Assert.Equal(PurchaseRequestItemStatus.Open, Assert.Single(request.Items).Status);
    }

    [Fact]
    public void Approve_ChoosesDefaultRouteAndStartsSourcing()
    {
        var automaticItem = NewItem(autoSourcing: true);
        var manualItem = NewItem();
        var request = Submit(NewRequest(automaticItem, manualItem));

        request.Approve(BudgetReviewResult.WithinBudget);

        Assert.Equal(PurchaseRequestStatus.Approved, request.Status);
        Assert.Equal(SourcingRoute.AutoSourcing, automaticItem.SourcingRoute);
        Assert.Equal(SourcingRoute.ManualRfq, manualItem.SourcingRoute);
        Assert.All(request.Items, item => Assert.Equal(PurchaseRequestItemStatus.InSourcing, item.Status));
    }

    [Fact]
    public void Approve_WithSoftOverrunAndReason_IsAllowed()
    {
        var request = Submit(NewRequest(NewItem()));

        request.Approve(BudgetReviewResult.SoftOverrun, "  approved after review  ");

        Assert.Equal("approved after review", request.ApprovalReason);
        Assert.Equal(BudgetReviewResult.SoftOverrun, request.BudgetResult);
    }

    [Fact]
    public void Approve_WithSoftOverrunWithoutReason_IsRejectedWithoutChangingItems()
    {
        var item = NewItem();
        var request = Submit(NewRequest(item));

        AssertViolation("procurement.purchase_request_budget_reason_required", () =>
            request.Approve(BudgetReviewResult.SoftOverrun));

        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
        Assert.Equal(PurchaseRequestItemStatus.Open, item.Status);
    }

    [Fact]
    public void Approve_WithHardBlock_IsRejected()
    {
        var request = Submit(NewRequest(NewItem()));

        AssertViolation("procurement.purchase_request_budget_hard_block", () =>
            request.Approve(BudgetReviewResult.HardBlock));

        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
    }

    [Fact]
    public void Approve_WithUnsupportedFrameworkRoute_IsAtomic()
    {
        var validItem = NewItem();
        var unsupportedItem = NewItem(route: SourcingRoute.FrameworkCallOff);
        var request = Submit(NewRequest(validItem, unsupportedItem));

        AssertViolation("procurement.sourcing_route_unsupported", () =>
            request.Approve(BudgetReviewResult.WithinBudget));

        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
        Assert.All(request.Items, item => Assert.Equal(PurchaseRequestItemStatus.Open, item.Status));
    }

    [Fact]
    public void Approve_WithDirectPoRoute_AllowsPurchaseOrderDraftWithoutReview()
    {
        var item = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(item)));

        request.CreateItemPurchaseOrderDraft(item.Id);

        Assert.Equal(PurchaseRequestItemStatus.PoDraft, item.Status);
    }

    [Fact]
    public void Reject_RequiresReasonAndMovesToRejected()
    {
        var request = Submit(NewRequest(NewItem()));

        AssertViolation("procurement.purchase_request_rejection_reason_required", () => request.Reject(" "));
        request.Reject("  duplicate request  ");

        Assert.Equal(PurchaseRequestStatus.Rejected, request.Status);
        Assert.Equal("duplicate request", request.RejectionReason);
    }

    [Fact]
    public void Cancel_RequiresReasonAndCancelsItems()
    {
        var item = NewItem();
        var request = NewRequest(item);

        AssertViolation("procurement.purchase_request_cancellation_reason_required", () => request.Cancel(" "));
        request.Cancel("  no longer needed  ");

        Assert.Equal(PurchaseRequestStatus.Cancelled, request.Status);
        Assert.Equal(PurchaseRequestItemStatus.Cancelled, item.Status);
        Assert.Equal("no longer needed", request.CancellationReason);
    }

    [Fact]
    public void Cancel_AfterPurchaseOrder_IsRejectedWithoutPartialChanges()
    {
        var orderedItem = NewItem(route: SourcingRoute.DirectPo);
        var untouchedItem = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(orderedItem, untouchedItem)));
        request.CreateItemPurchaseOrderDraft(orderedItem.Id);
        request.RecordItemOrder(orderedItem.Id, new Quantity(2m, "EA"));

        AssertViolation("procurement.purchase_request_has_purchase_order", () => request.Cancel("cancel"));

        Assert.Equal(PurchaseRequestItemStatus.Ordered, orderedItem.Status);
        Assert.Equal(PurchaseRequestItemStatus.InSourcing, untouchedItem.Status);
        Assert.Equal(PurchaseRequestStatus.PartlyOrdered, request.Status);
    }

    [Fact]
    public void OrderAndReceipt_RecalculateRequestLifecycle()
    {
        var firstItem = NewItem(route: SourcingRoute.DirectPo, quantity: 10m);
        var secondItem = NewItem(route: SourcingRoute.DirectPo, quantity: 4m);
        var request = Approve(Submit(NewRequest(firstItem, secondItem)));

        request.CreateItemPurchaseOrderDraft(firstItem.Id);
        request.RecordItemOrder(firstItem.Id, new Quantity(10m, "EA"));
        Assert.Equal(PurchaseRequestStatus.PartlyOrdered, request.Status);

        request.CreateItemPurchaseOrderDraft(secondItem.Id);
        request.RecordItemOrder(secondItem.Id, new Quantity(4m, "EA"));
        Assert.Equal(PurchaseRequestStatus.Ordered, request.Status);

        request.RecordItemReceipt(firstItem.Id, new Quantity(3m, "EA"));
        Assert.Equal(PurchaseRequestStatus.PartlyDelivered, request.Status);
        Assert.Equal(PurchaseRequestItemStatus.PartlyDelivered, firstItem.Status);

        request.RecordItemReceipt(firstItem.Id, new Quantity(7m, "EA"));
        request.RecordItemReceipt(secondItem.Id, new Quantity(4m, "EA"));
        Assert.Equal(PurchaseRequestStatus.Delivered, request.Status);

        request.CloseItem(firstItem.Id);
        Assert.Equal(PurchaseRequestStatus.Delivered, request.Status);
        request.CloseItem(secondItem.Id);
        Assert.Equal(PurchaseRequestStatus.Closed, request.Status);
    }

    [Fact]
    public void RecordOrder_CannotExceedRequestedQuantity()
    {
        var item = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(item)));
        request.CreateItemPurchaseOrderDraft(item.Id);

        AssertViolation("procurement.purchase_request_quantity_invalid", () =>
            request.RecordItemOrder(item.Id, new Quantity(11m, "EA")));

        Assert.Equal(Quantity.Zero("EA"), item.OrderedQuantity);
        Assert.Equal(PurchaseRequestItemStatus.PoDraft, item.Status);
    }

    [Fact]
    public void RecordReceipt_CannotExceedOrderedQuantity()
    {
        var item = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(item)));
        request.CreateItemPurchaseOrderDraft(item.Id);
        request.RecordItemOrder(item.Id, new Quantity(5m, "EA"));

        AssertViolation("procurement.purchase_request_receipt_quantity_invalid", () =>
            request.RecordItemReceipt(item.Id, new Quantity(6m, "EA")));
    }

    [Fact]
    public void DuplicateFlag_DoesNotBlockApprovalAndClearRequiresReviewNote()
    {
        var duplicate = NewItem();
        var original = NewItem();
        var request = NewRequest(duplicate, original);
        request.FlagItemAsDuplicate(duplicate.Id, original.Id);
        request.Submit();
        request.Approve(BudgetReviewResult.WithinBudget);

        Assert.True(duplicate.IsDuplicate);
        AssertViolation("procurement.purchase_request_duplicate_review_note_required", () =>
            request.ClearItemDuplicateFlag(duplicate.Id, " "));

        request.ClearItemDuplicateFlag(duplicate.Id, "  checked and kept  ");
        Assert.False(duplicate.IsDuplicate);
        Assert.Null(duplicate.DuplicateOfItemId);
        Assert.Equal("checked and kept", duplicate.DuplicateReviewNote);
    }

    [Fact]
    public void ReceiptWithDifferentUnit_IsRejected()
    {
        var item = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(item)));
        request.CreateItemPurchaseOrderDraft(item.Id);
        request.RecordItemOrder(item.Id, new Quantity(2m, "EA"));

        AssertViolation("kernel.unit_mismatch", () =>
            request.RecordItemReceipt(item.Id, new Quantity(1m, "KG")));
    }

    [Fact]
    public void CreateManual_WithExplicitSourcingRoute_KeepsRoute()
    {
        var item = PurchaseRequestItem.CreateManual(
            Guid.CreateVersion7(), Guid.NewGuid(), "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15),
            sourcingRoute: SourcingRoute.DirectPo);

        Assert.Equal(SourcingRoute.DirectPo, item.SourcingRoute);
    }

    [Fact]
    public void CreateManual_WithAutoSourcingButNoMaterial_IsRejected()
    {
        AssertViolation("procurement.sourcing_route_invalid", () => PurchaseRequestItem.CreateManual(
            Guid.CreateVersion7(), null, "Cement", new Quantity(5m, "EA"),
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2027, 1, 15),
            sourcingRoute: SourcingRoute.AutoSourcing));
    }

    [Fact]
    public void MarkAwaitingReview_OnDirectPoLine_IsRejectedWithoutChangingStatus()
    {
        var item = NewItem(route: SourcingRoute.DirectPo);
        var request = Approve(Submit(NewRequest(item)));

        AssertViolation("procurement.sourcing_route_mismatch", () =>
            request.MarkItemAwaitingReview(item.Id));

        Assert.Equal(PurchaseRequestItemStatus.InSourcing, item.Status);
    }

    [Fact]
    public void MarkAwaitingReview_OnAutoSourcingLine_IsRejected()
    {
        var item = NewItem(autoSourcing: true);
        var request = Approve(Submit(NewRequest(item)));

        AssertViolation("procurement.sourcing_route_mismatch", () =>
            request.MarkItemAwaitingReview(item.Id));

        Assert.Equal(PurchaseRequestItemStatus.InSourcing, item.Status);
    }

    [Fact]
    public void CreatePurchaseOrderDraft_OnManualRfqLineInSourcing_RequiresReview()
    {
        var item = NewItem(route: SourcingRoute.ManualRfq);
        var request = Approve(Submit(NewRequest(item)));

        AssertViolation("procurement.sourcing_route_mismatch", () =>
            request.CreateItemPurchaseOrderDraft(item.Id));

        Assert.Equal(PurchaseRequestItemStatus.InSourcing, item.Status);
    }

    [Fact]
    public void CreatePurchaseOrderDraft_OnAutoSourcingLineInSourcing_IsRejected()
    {
        var item = NewItem(autoSourcing: true);
        var request = Approve(Submit(NewRequest(item)));

        AssertViolation("procurement.sourcing_route_mismatch", () =>
            request.CreateItemPurchaseOrderDraft(item.Id));

        Assert.Equal(PurchaseRequestItemStatus.InSourcing, item.Status);
    }

    [Fact]
    public void CreatePurchaseOrderDraft_AfterManualRfqReview_IsAllowed()
    {
        var item = NewItem(route: SourcingRoute.ManualRfq);
        var request = Approve(Submit(NewRequest(item)));
        request.MarkItemAwaitingReview(item.Id);

        request.CreateItemPurchaseOrderDraft(item.Id);

        Assert.Equal(PurchaseRequestItemStatus.PoDraft, item.Status);
    }

    [Fact]
    public void RecordOrder_AcrossTwoDrafts_CannotExceedRequestedQuantity()
    {
        var item = NewItem(route: SourcingRoute.DirectPo, quantity: 10m);
        var request = Approve(Submit(NewRequest(item)));
        request.CreateItemPurchaseOrderDraft(item.Id);
        request.RecordItemOrder(item.Id, new Quantity(6m, "EA"));
        request.CreateItemPurchaseOrderDraft(item.Id);

        AssertViolation("procurement.purchase_request_quantity_invalid", () =>
            request.RecordItemOrder(item.Id, new Quantity(5m, "EA")));

        Assert.Equal(6m, item.OrderedQuantity.Amount);
        Assert.Equal(PurchaseRequestItemStatus.PoDraft, item.Status);
    }
}
