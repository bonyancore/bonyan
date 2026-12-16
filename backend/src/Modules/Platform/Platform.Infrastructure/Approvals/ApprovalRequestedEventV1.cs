namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// <c>platform.approval.requested.v1</c> payload (PLT-209 decision D1). It carries the record
/// number, the approver ids and the requester id so a notification handler needs no query into
/// the approval tables and no notification logic moves into the approval service.
/// </summary>
public sealed record ApprovalRequestedEventV1(
    Guid Id,
    string RecordType,
    Guid RecordId,
    string RecordNumber,
    string Status,
    decimal Amount,
    string Currency,
    IReadOnlyList<Guid> ApproverIds,
    Guid RequesterId)
{
    public const string EventTypeName = "platform.approval.requested.v1";

    public static ApprovalRequestedEventV1 Create(
        Guid instanceId,
        string recordType,
        Guid recordId,
        string? recordNumber,
        string status,
        decimal amount,
        string currency,
        IReadOnlyList<Guid> approverIds,
        Guid requesterId) =>
        new(
            instanceId,
            recordType,
            recordId,
            string.IsNullOrWhiteSpace(recordNumber) ? recordId.ToString() : recordNumber.Trim(),
            status,
            amount,
            currency.ToUpperInvariant(),
            approverIds,
            requesterId);
}
