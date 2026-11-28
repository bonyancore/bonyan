using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public class PurchaseRequestTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 2, 3, 4, 0, TimeSpan.FromHours(2));

    [Fact]
    public void Create_WithValidValues_StartsAsDraftAndNormalizesCreatedAtToUtc()
    {
        var id = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var requestedBy = Guid.NewGuid();
        var tenantId = TenantId.New();
        var request = PurchaseRequest.Create(id, projectId, requestedBy, tenantId, CreatedAt);

        Assert.Equal(id, request.Id);
        Assert.Equal(projectId, request.ProjectId);
        Assert.Equal(requestedBy, request.RequestedBy);
        Assert.Equal(tenantId, request.TenantId);
        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
        Assert.Equal(CreatedAt.UtcDateTime, request.CreatedAt);
        Assert.Empty(request.Items);
    }

    [Fact]
    public void Create_WithEmptyRequiredId_ThrowsDomainRuleViolation()
    {
        var exception = Assert.Throws<DomainRuleViolation>(() =>
            PurchaseRequest.Create(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), TenantId.New(), CreatedAt));

        Assert.Equal("procurement.purchase_request_id_required", exception.Code);
    }

    [Fact]
    public void Create_WithoutProject_ThrowsDomainRuleViolation()
    {
        var exception = Assert.Throws<DomainRuleViolation>(() =>
            PurchaseRequest.Create(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), TenantId.New(), CreatedAt));

        Assert.Equal("procurement.purchase_request_project_required", exception.Code);
    }

    [Fact]
    public void Create_WithoutRequester_ThrowsDomainRuleViolation()
    {
        var exception = Assert.Throws<DomainRuleViolation>(() =>
            PurchaseRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, TenantId.New(), CreatedAt));

        Assert.Equal("procurement.purchase_request_requester_required", exception.Code);
    }

    [Fact]
    public void Create_WithoutTenant_ThrowsDomainRuleViolation()
    {
        var exception = Assert.Throws<DomainRuleViolation>(() =>
            PurchaseRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), default, CreatedAt));

        Assert.Equal("procurement.purchase_request_tenant_required", exception.Code);
    }

    [Fact]
    public void Create_WithoutCreationTime_ThrowsDomainRuleViolation()
    {
        var exception = Assert.Throws<DomainRuleViolation>(() =>
            PurchaseRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), TenantId.New(), default));

        Assert.Equal("procurement.purchase_request_created_at_required", exception.Code);
    }

    [Fact]
    public void AddItem_WhenDraft_AddsItem()
    {
        var request = CreateRequest();
        var item = CreateItem();

        request.AddItem(item);

        Assert.Single(request.Items);
        Assert.Same(item, request.Items[0]);
        Assert.Equal(request.Id, item.PurchaseRequestId);
        Assert.Equal(request.TenantId, item.TenantId);
    }

    [Fact]
    public void AddItem_WhenItemIsNull_ThrowsDomainRuleViolation()
    {
        var request = CreateRequest();

        var exception = Assert.Throws<DomainRuleViolation>(() => request.AddItem(null!));

        Assert.Equal("procurement.purchase_request_item_required", exception.Code);
    }

    [Fact]
    public void Submit_WithAtLeastOneItem_MovesToSubmitted()
    {
        var request = CreateRequestWithItem();

        request.Submit();

        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
    }

    [Fact]
    public void Submit_WithoutItems_ThrowsAndKeepsDraftStatus()
    {
        var request = CreateRequest();

        var exception = Assert.Throws<DomainRuleViolation>(request.Submit);

        Assert.Equal("procurement.purchase_request_items_required", exception.Code);
        Assert.Equal(PurchaseRequestStatus.Draft, request.Status);
    }

    [Fact]
    public void Approve_WhenSubmitted_MovesToApproved()
    {
        var request = CreateSubmittedRequest();

        request.Approve();

        Assert.Equal(PurchaseRequestStatus.Approved, request.Status);
    }

    [Fact]
    public void Reject_WhenSubmitted_MovesToRejected()
    {
        var request = CreateSubmittedRequest();

        request.Reject("Missing project approval");

        Assert.Equal(PurchaseRequestStatus.Rejected, request.Status);
        Assert.Equal("Missing project approval", request.RejectionReason);
    }

    [Fact]
    public void Reject_WithoutReason_ThrowsAndKeepsSubmittedStatus()
    {
        var request = CreateSubmittedRequest();

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Reject());

        Assert.Equal("procurement.purchase_request_reject_reason_required", exception.Code);
        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
    }

    [Theory]
    [InlineData(PurchaseRequestStatus.Draft)]
    [InlineData(PurchaseRequestStatus.Approved)]
    [InlineData(PurchaseRequestStatus.Rejected)]
    [InlineData(PurchaseRequestStatus.Cancelled)]
    public void Approve_WhenNotSubmitted_ThrowsDomainRuleViolation(PurchaseRequestStatus status)
    {
        var request = CreateRequestWithStatus(status);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Approve());

        Assert.Equal("procurement.purchase_request_invalid_transition", exception.Code);
        Assert.Equal(status, request.Status);
    }

    [Theory]
    [InlineData(PurchaseRequestStatus.Draft)]
    [InlineData(PurchaseRequestStatus.Approved)]
    [InlineData(PurchaseRequestStatus.Rejected)]
    [InlineData(PurchaseRequestStatus.Cancelled)]
    public void Reject_WhenNotSubmitted_ThrowsDomainRuleViolation(PurchaseRequestStatus status)
    {
        var request = CreateRequestWithStatus(status);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Reject());

        Assert.Equal("procurement.purchase_request_invalid_transition", exception.Code);
        Assert.Equal(status, request.Status);
    }

    [Theory]
    [InlineData(PurchaseRequestStatus.Draft)]
    [InlineData(PurchaseRequestStatus.Submitted)]
    public void Cancel_WhenDraftOrSubmitted_MovesToCancelled(PurchaseRequestStatus status)
    {
        var request = CreateRequestWithStatus(status);

        request.Cancel("No longer required");

        Assert.Equal(PurchaseRequestStatus.Cancelled, request.Status);
    }

    [Theory]
    [InlineData(PurchaseRequestStatus.Rejected)]
    [InlineData(PurchaseRequestStatus.Cancelled)]
    public void Cancel_WhenApprovedRejectedOrCancelled_ThrowsDomainRuleViolation(PurchaseRequestStatus status)
    {
        var request = CreateRequestWithStatus(status);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Cancel("No longer required"));

        Assert.Equal("procurement.purchase_request_invalid_transition", exception.Code);
        Assert.Equal(status, request.Status);
    }

    [Fact]
    public void AddItem_AfterSubmission_ThrowsDomainRuleViolation()
    {
        var request = CreateSubmittedRequest();

        var exception = Assert.Throws<DomainRuleViolation>(() => request.AddItem(CreateItem()));

        Assert.Equal("procurement.purchase_request_invalid_transition", exception.Code);
        Assert.Single(request.Items);
    }

    private static PurchaseRequest CreateRequest() =>
        PurchaseRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), TenantId.New(), CreatedAt);

    private static PurchaseRequest CreateRequestWithItem()
    {
        var request = CreateRequest();
        request.AddItem(CreateItem());
        return request;
    }

    private static PurchaseRequest CreateSubmittedRequest()
    {
        var request = CreateRequestWithItem();
        request.Submit();
        return request;
    }

    private static PurchaseRequest CreateRequestWithStatus(PurchaseRequestStatus status)
    {
        var request = status is PurchaseRequestStatus.Submitted or PurchaseRequestStatus.Approved or PurchaseRequestStatus.Rejected
            ? CreateSubmittedRequest()
            : CreateRequest();

        if (status == PurchaseRequestStatus.Approved)
            request.Approve();
        else if (status == PurchaseRequestStatus.Rejected)
            request.Reject("Rejected for test");
        else if (status == PurchaseRequestStatus.Cancelled)
            request.Cancel("Cancelled for test");

        return request;
    }

    private static PurchaseRequestItem CreateItem() => new("Portland cement", new Quantity(20m, "BAG"));

    [Fact]
    public void ApproveWithRouting_AppliesDefaultAndExplicitRoutesAndApprovalMetadata()
    {
        var request = CreateRequest();
        var manualItem = CreateItem();
        var autoItem = new PurchaseRequestItem("Steel bars", new Quantity(10m, "TON"), Guid.NewGuid(), true);
        var directPoItem = CreateItem();
        request.AddItem(manualItem);
        request.AddItem(autoItem);
        request.AddItem(directPoItem);
        request.Submit(CreatedAt);
        var approver = Guid.NewGuid();

        request.ApproveWithRouting(
            routeOverrides: new Dictionary<Guid, PurchaseRequestRoute>
            {
                [directPoItem.Id] = PurchaseRequestRoute.DirectPo,
            },
            approvedBy: approver,
            approvedAt: CreatedAt);

        Assert.Equal(PurchaseRequestRoute.ManualRfq, manualItem.Route);
        Assert.Equal(PurchaseRequestLineStatus.Open, manualItem.Status);
        Assert.Equal(PurchaseRequestRoute.AutoSourcing, autoItem.Route);
        Assert.Equal(PurchaseRequestLineStatus.InSourcing, autoItem.Status);
        Assert.Equal(PurchaseRequestRoute.DirectPo, directPoItem.Route);
        Assert.Equal(approver, request.ApprovedBy);
        Assert.Equal(CreatedAt.UtcDateTime, request.ApprovedAt);
    }

    [Fact]
    public void ApproveWithRouting_WhenAnyLineHasInvalidBudget_DoesNotPartiallyMutateRequest()
    {
        var request = CreateRequest();
        var firstItem = CreateItem();
        var overrunItem = CreateItem();
        request.AddItem(firstItem);
        request.AddItem(overrunItem);
        request.Submit(CreatedAt);
        overrunItem.RecordBudgetCheck(PurchaseRequestBudgetResult.SoftOverrun);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Approve());

        Assert.Equal("procurement.purchase_request_budget_reason_required", exception.Code);
        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
        Assert.All(request.Items, item => Assert.Null(item.Route));
        Assert.All(request.Items, item => Assert.Equal(PurchaseRequestLineStatus.Open, item.Status));
    }

    [Fact]
    public void ApproveWithRouting_WhenBudgetIsHardBlocked_RejectsApproval()
    {
        var request = CreateRequestWithItem();
        request.Submit(CreatedAt);
        request.Items[0].RecordBudgetCheck(PurchaseRequestBudgetResult.HardBlock);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Approve());

        Assert.Equal("procurement.purchase_request_budget_hard_block", exception.Code);
        Assert.Equal(PurchaseRequestStatus.Submitted, request.Status);
    }

    [Fact]
    public void ApproveWithRouting_WhenSoftOverrunHasReason_AllowsApprovalAndStoresReason()
    {
        var request = CreateRequestWithItem();
        var line = request.Items[0];
        request.Submit(CreatedAt);
        line.RecordBudgetCheck(PurchaseRequestBudgetResult.SoftOverrun);

        request.ApproveWithRouting(budgetReasons: new Dictionary<Guid, string> { [line.Id] = "Approved contingency" });

        Assert.Equal(PurchaseRequestStatus.Approved, request.Status);
        Assert.Equal("Approved contingency", line.BudgetReason);
    }

    [Fact]
    public void Cancel_RequiresReasonAndCancelsAllLines()
    {
        var request = CreateRequestWithItem();
        var line = request.Items[0];

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Cancel());
        Assert.Equal("procurement.purchase_request_cancel_reason_required", exception.Code);

        request.Cancel("Duplicate request");

        Assert.Equal(PurchaseRequestStatus.Cancelled, request.Status);
        Assert.Equal(PurchaseRequestLineStatus.Cancelled, line.Status);
        Assert.Equal("Duplicate request", request.CancellationReason);
    }

    [Fact]
    public void Cancel_AfterPurchaseOrderIssue_IsRejected()
    {
        var request = CreateRequestWithItem();
        var line = request.Items[0];
        request.Submit(CreatedAt);
        request.ApproveWithRouting(routeOverrides: new Dictionary<Guid, PurchaseRequestRoute> { [line.Id] = PurchaseRequestRoute.DirectPo });
        request.StartPurchaseOrderDraft(line.Id);
        request.RecordPurchaseOrderIssued(line.Id, line.Quantity.Amount);

        var exception = Assert.Throws<DomainRuleViolation>(() => request.Cancel("Cancel issued order"));

        Assert.Equal("procurement.purchase_request_has_issued_po", exception.Code);
        Assert.Equal(PurchaseRequestStatus.Ordered, request.Status);
    }

    [Fact]
    public void LineTransitions_RollUpRequestStatusThroughOrderDeliveryAndClose()
    {
        var request = CreateRequest();
        var first = CreateItem();
        var second = CreateItem();
        request.AddItem(first);
        request.AddItem(second);
        request.Submit(CreatedAt);
        request.Approve();

        request.StartPurchaseOrderDraft(first.Id);
        request.RecordPurchaseOrderIssued(first.Id, first.Quantity.Amount);
        Assert.Equal(PurchaseRequestStatus.PartlyOrdered, request.Status);

        request.StartPurchaseOrderDraft(second.Id);
        request.RecordPurchaseOrderIssued(second.Id, second.Quantity.Amount);
        Assert.Equal(PurchaseRequestStatus.Ordered, request.Status);

        request.RecordAcceptedDelivery(first.Id, 10m);
        Assert.Equal(PurchaseRequestStatus.PartlyDelivered, request.Status);
        request.RecordAcceptedDelivery(first.Id, 10m);
        request.RecordAcceptedDelivery(second.Id, second.Quantity.Amount);
        Assert.Equal(PurchaseRequestStatus.Delivered, request.Status);

        request.CloseLine(first.Id);
        request.CloseLine(second.Id);
        Assert.Equal(PurchaseRequestStatus.Closed, request.Status);
    }

    [Fact]
    public void MarkAndClearDuplicate_TracksFlagAndRequiresReviewNote()
    {
        var request = CreateRequest();
        var duplicate = CreateItem();
        var original = CreateItem();
        request.AddItem(duplicate);
        request.AddItem(original);

        request.MarkDuplicateOf(duplicate.Id, original.Id);
        Assert.True(request.DuplicateFlag);

        request.Submit(CreatedAt);
        var exception = Assert.Throws<DomainRuleViolation>(() => request.ClearDuplicate(duplicate.Id, "  "));
        Assert.Equal("procurement.purchase_request_duplicate_clear_note_required", exception.Code);

        request.ClearDuplicate(duplicate.Id, "Reviewed as separate requirement");
        Assert.False(request.DuplicateFlag);
        Assert.Null(duplicate.DuplicateOfLineId);
        Assert.Equal("Reviewed as separate requirement", duplicate.DuplicateClearNote);
    }

    [Fact]
    public void MarkDuplicateOf_RejectsLineOutsideTheRequest()
    {
        var request = CreateRequestWithItem();

        var exception = Assert.Throws<DomainRuleViolation>(() =>
            request.MarkDuplicateOf(request.Items[0].Id, Guid.NewGuid()));

        Assert.Equal("procurement.purchase_request_duplicate_line_not_found", exception.Code);
    }

    [Fact]
    public void SetSourceEvent_SetsSiteRequestOrigin()
    {
        var request = CreateRequest();

        request.SetSourceEvent(Guid.NewGuid());

        Assert.Equal(PurchaseRequestOrigin.SiteRequest, request.Origin);
    }
}
