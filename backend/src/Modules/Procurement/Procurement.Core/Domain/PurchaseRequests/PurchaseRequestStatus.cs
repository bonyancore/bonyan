namespace Construction.Procurement.Core.Domain.PurchaseRequests;

public enum PurchaseRequestStatus
{
    Draft,
    Submitted,
    Approved,
    PartlyOrdered,
    Ordered,
    PartlyDelivered,
    Delivered,
    Closed,
    Rejected,
    Cancelled,
}
