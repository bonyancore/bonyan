namespace Construction.Procurement.Core.Domain.PurchaseRequests;

public enum PurchaseRequestBudgetResult
{
    NotChecked,
    Ok,
    SoftOverrun,
    HardBlock,
    NoBudget,
}
