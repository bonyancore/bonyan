namespace Construction.Procurement.Core.Domain.PurchaseOrders;

public enum PurchaseOrderStatus
{
    Draft,
    PendingApproval,
    Approved,
    Issued,
    Cancelled,
    Closed
}

public enum PurchaseOrderVersionStatus
{
    Draft,
    PendingApproval,
    Approved,
    Issued,
    Superseded,
    Cancelled
}

public enum PurchaseOrderOrigin
{
    Manual,
    PurchaseRequest,
    RfqAward
}

public enum ProcurementBudgetMode
{
    Off,
    Warn,
    Block
}

public enum ProcurementBudgetDecision
{
    NotChecked,
    WithinBudget,
    Warning,
    HardBlock
}
