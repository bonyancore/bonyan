namespace Construction.Procurement.Core.Domain.PurchaseRequests;

/// <summary>Lifecycle of a purchase request. Post-approval statuses are derived from its items.</summary>
public enum PurchaseRequestStatus
{
    Draft,
    Submitted,
    Rejected,
    Approved,
    PartlyOrdered,
    Ordered,
    PartlyDelivered,
    Delivered,
    Closed,
    Cancelled
}

/// <summary>Lifecycle of one requested material line.</summary>
public enum PurchaseRequestItemStatus
{
    Open,
    InSourcing,
    AwaitingReview,
    PoDraft,
    Ordered,
    PartlyDelivered,
    Delivered,
    Closed,
    Cancelled
}

/// <summary>How an approved item is sourced.</summary>
public enum SourcingRoute
{
    AutoSourcing,
    ManualRfq,
    DirectPo,
    FrameworkCallOff
}

/// <summary>Budget result supplied by the application layer during approval.</summary>
public enum BudgetReviewResult
{
    WithinBudget,
    SoftOverrun,
    HardBlock,
    NotChecked
}
