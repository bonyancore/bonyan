using System.Text.Json.Serialization;

namespace Construction.Platform.Contracts;

public sealed record ApprovalOutcomeEvent(
    Guid Id,
    string RecordType,
    Guid RecordId,
    string Status,
    decimal Amount,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RecordNumber = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RequesterId = null)
{
    public const string ApprovedEventType = "platform.approval.approved.v1";
    public const string RejectedEventType = "platform.approval.rejected.v1";
    public const string ReturnedEventType = "platform.approval.returned.v1";
    public const string CancelledEventType = "platform.approval.cancelled.v1";
}
