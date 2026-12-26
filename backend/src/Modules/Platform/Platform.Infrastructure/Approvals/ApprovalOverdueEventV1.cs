namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// PLT-216b <c>platform.approval.overdue.v1</c> payload. Emitted by the escalation job once per
/// overdue step for a reminder and once when an escalation approver set is configured.
/// </summary>
public sealed record ApprovalOverdueEventV1(
    Guid Id,
    string Kind,
    Guid StepId,
    int StepOrder,
    string RecordType,
    Guid RecordId,
    string RecordNumber,
    decimal Amount,
    string Currency,
    int OverdueHours,
    IReadOnlyList<Guid> ApproverIds)
{
    public const string EventTypeName = "platform.approval.overdue.v1";
    public const string ReminderKind = "reminder";
    public const string EscalationKind = "escalation";
    public const string ReminderTemplateCode = "approval.reminder";
    public const string EscalationTemplateCode = "approval.escalation";

    public static ApprovalOverdueEventV1 Create(
        Guid instanceId,
        string kind,
        Guid stepId,
        int stepOrder,
        string recordType,
        Guid recordId,
        string? recordNumber,
        decimal amount,
        string currency,
        int overdueHours,
        IReadOnlyList<Guid> approverIds) =>
        new(
            instanceId,
            kind,
            stepId,
            stepOrder,
            recordType,
            recordId,
            string.IsNullOrWhiteSpace(recordNumber) ? recordId.ToString() : recordNumber.Trim(),
            amount,
            currency.ToUpperInvariant(),
            overdueHours,
            approverIds);
}
