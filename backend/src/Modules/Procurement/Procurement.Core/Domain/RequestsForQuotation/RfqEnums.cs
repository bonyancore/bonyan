namespace Construction.Procurement.Core.Domain.RequestsForQuotation;

public enum RfqStatus
{
    Draft,
    Sent,
    Closed,
    Awarded,
    Cancelled
}

public enum RfqInvitationStatus
{
    Invited,
    Viewed,
    Quoted,
    Declined,
    NoResponse
}

public enum QuoteStatus
{
    Received,
    Revised,
    Shortlisted,
    Rejected,
    Selected,
    Expired,
    Withdrawn,
    Superseded
}

public enum QuoteChannel
{
    Paper,
    Phone,
    Email,
    Portal,
    Whatsapp,
    Upload
}

public enum QuoteSpecMatch
{
    Match,
    Partial,
    NoMatch
}

public static class QuoteExclusionReason
{
    public const string Late = "late";
    public const string NotEligible = "not_eligible";
    public const string TooLate = "too_late";
    public const string SpecNoMatch = "spec_no_match";
    public const string SpecPartial = "spec_partial";
    public const string SupplierBlocked = "supplier_blocked";
    public const string Expired = "expired";
    public const string PartialQuantity = "partial_quantity";
    public const string BelowMinimumOrder = "below_min_order";
}
