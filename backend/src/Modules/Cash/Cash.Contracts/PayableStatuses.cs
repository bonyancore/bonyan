namespace Construction.Cash.Contracts;

/// <summary>Payable lifecycle states (Spec 10 §4.2 / BR-CSH-21).</summary>
public static class PayableStatuses
{
    public const string Registered = "registered";
    public const string Matched = "matched";
    public const string Approved = "approved";
    public const string Scheduled = "scheduled";
    public const string PartlyPaid = "partly_paid";
    public const string Paid = "paid";
    public const string Disputed = "disputed";
    public const string Cancelled = "cancelled";
}
