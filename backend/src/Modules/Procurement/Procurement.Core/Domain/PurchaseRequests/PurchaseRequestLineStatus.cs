namespace Construction.Procurement.Core.Domain.PurchaseRequests;

public enum PurchaseRequestLineStatus
{
    Open,
    InSourcing,
    AwaitingReview,
    PoDraft,
    Ordered,
    PartlyDelivered,
    Delivered,
    Closed,
    Cancelled,
}
