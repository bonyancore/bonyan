using System.Text.Json.Serialization;

namespace Construction.Platform.Contracts;

public sealed record ApprovalOutcomeEvent(
    Guid Id,
    string RecordType,
    Guid RecordId,
    string Status,
    decimal Amount,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null)
{
    public const string ApprovedEventType = "platform.approval.approved.v1";
    public const string RejectedEventType = "platform.approval.rejected.v1";
}
