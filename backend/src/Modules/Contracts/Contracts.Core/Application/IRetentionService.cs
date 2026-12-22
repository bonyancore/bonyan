using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IRetentionService
{
    Task<Result<RetentionSummaryDto>> GetSummaryAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<RetentionLedgerEntryDto>>> GetLedgerAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<RetentionReleaseDto>> RequestReleaseAsync(
        Guid contractId,
        Guid actorId,
        RequestRetentionReleaseRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<RetentionReleaseDto>> ApproveAsync(
        Guid releaseId,
        Guid actorId,
        ApproveRetentionReleaseRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<RetentionReleaseDto>> RejectAsync(
        Guid releaseId,
        Guid actorId,
        RetentionDecisionReasonRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<RetentionReleaseDto>> CancelAsync(
        Guid releaseId,
        Guid actorId,
        RetentionDecisionReasonRequest request,
        bool includeAmounts,
        CancellationToken ct = default);
}
