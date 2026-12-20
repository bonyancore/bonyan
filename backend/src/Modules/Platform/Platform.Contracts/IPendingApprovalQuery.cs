namespace Construction.Platform.Contracts;

public interface IPendingApprovalQuery
{
    /// <summary>Pending approval instances of the current tenant with the approvers of the active step.</summary>
    Task<IReadOnlyList<PendingApprovalDto>> ListAsync(CancellationToken ct = default);
}

public sealed record PendingApprovalDto(
    Guid InstanceId,
    string RecordType,
    Guid RecordId,
    Guid? ProjectId,
    decimal Amount,
    string Currency,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    int RowVersion,
    IReadOnlyList<Guid> ApproverIds,
    string Status,
    string PolicyCode,
    int PolicyVersion,
    string? ActiveStepStatus);
