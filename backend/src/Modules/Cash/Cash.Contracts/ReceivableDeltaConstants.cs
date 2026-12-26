namespace Construction.Cash.Contracts;

/// <summary>CSH-207 receivable collection follow-up statuses.</summary>
public static class ReceivableFollowUpStatuses
{
    public const string Open      = "open";
    public const string Contacted = "contacted";
    public const string Promised  = "promised";
    public const string Resolved  = "resolved";
    public const string Cancelled = "cancelled";

    public static bool IsValid(string? status) => status is
        Open or Contacted or Promised or Resolved or Cancelled;
}

/// <summary>CSH-207 receivable write-off request statuses.</summary>
public static class ReceivableWriteOffStatuses
{
    public const string Pending  = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Executed = "executed";
}

/// <summary>CSH-212 bank statement line match source.</summary>
public static class BankStatementMatchTypes
{
    public const string Auto   = "auto";
    public const string Manual = "manual";
}

/// <summary>Approval record type used for receivable write-off requests.</summary>
public static class CashApprovalRecordTypes
{
    public const string WriteOff = "cash.write_off";
}
