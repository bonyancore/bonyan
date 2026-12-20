using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Staged retention release request and approval lifecycle (<c>contracts.retention_releases</c>, Spec 09 §4.24, §5.6).
/// </summary>
public sealed class RetentionRelease : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private RetentionRelease() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string ReleaseNumber { get; private set; } = string.Empty;
    public RetentionReleaseStage Stage { get; private set; }
    public decimal RequestedAmount { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public RetentionReleaseStatus Status { get; private set; }
    public string GateSnapshotJson { get; private set; } = "{}";
    public DateOnly? ExpectedReceiptDate { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionReason { get; private set; }
    public string? Note { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Result<RetentionRelease> CreateRequest(
        TenantId tenantId,
        Guid contractId,
        Guid projectId,
        string releaseNumber,
        RetentionReleaseStage stage,
        decimal requestedAmount,
        string gateSnapshotJson,
        DateOnly? expectedReceiptDate,
        string? note,
        Guid actorId,
        DateTimeOffset now,
        Guid? explicitId = null)
    {
        var normalized = Math.Round(requestedAmount, 4, MidpointRounding.AwayFromZero);
        if (normalized <= 0m)
        {
            return Result.Failure<RetentionRelease>(Error.Validation(
                ContractsErrorCodes.ReleaseExceedsBalance,
                "Requested retention release amount must be positive."));
        }

        if (string.IsNullOrWhiteSpace(releaseNumber))
        {
            return Result.Failure<RetentionRelease>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                "Release number is required."));
        }

        return Result.Success(new RetentionRelease
        {
            Id = explicitId is { } id && id != Guid.Empty ? id : Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            ProjectId = projectId,
            ReleaseNumber = releaseNumber.Trim(),
            Stage = stage,
            RequestedAmount = normalized,
            ApprovedAmount = null,
            Status = RetentionReleaseStatus.Requested,
            GateSnapshotJson = string.IsNullOrWhiteSpace(gateSnapshotJson) ? "{}" : gateSnapshotJson,
            ExpectedReceiptDate = expectedReceiptDate,
            ApprovalInstanceId = null,
            RequestedBy = actorId,
            RequestedAt = now,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        });
    }

    public void AttachApprovalInstance(Guid approvalInstanceId)
    {
        ApprovalInstanceId = approvalInstanceId;
    }

    public Result Approve(
        decimal? approvedAmount,
        string? reason,
        decimal maxReleasable,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != RetentionReleaseStatus.Requested)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (actorId == RequestedBy)
        {
            return Result.Failure(Error.Forbidden(
                ContractsErrorCodes.SelfApprovalNotAllowed,
                ContractsErrorCodes.English(ContractsErrorCodes.SelfApprovalNotAllowed)));
        }

        var finalAmount = Math.Round(approvedAmount ?? RequestedAmount, 4, MidpointRounding.AwayFromZero);
        if (finalAmount <= 0m || finalAmount > RequestedAmount || finalAmount > maxReleasable)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.ReleaseExceedsBalance,
                ContractsErrorCodes.English(ContractsErrorCodes.ReleaseExceedsBalance)));
        }

        ApprovedAmount = finalAmount;
        Status = RetentionReleaseStatus.Approved;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Reject(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != RetentionReleaseStatus.Requested)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.ChangeReasonRequired,
                "A rejection reason is required."));
        }

        Status = RetentionReleaseStatus.Rejected;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Cancel(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != RetentionReleaseStatus.Requested)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.ChangeReasonRequired,
                "A cancellation reason is required."));
        }

        Status = RetentionReleaseStatus.Cancelled;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }
}
