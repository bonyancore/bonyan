using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IPaymentApplicationService
{
    Task<Result<IReadOnlyList<PaymentApplicationSummaryDto>>> ListAsync(
        Guid actorId,
        Guid? contractId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationListPageDto>> SearchAsync(
        Guid actorId,
        Guid? contractId,
        Guid? projectId,
        string? status,
        string? search,
        int page,
        int pageSize,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> GetAsync(
        Guid actorId,
        Guid applicationId,
        bool includeAmounts,
        bool includeDetails = true,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> CreateAsync(
        Guid contractId,
        Guid actorId,
        CreatePaymentApplicationRequest request,
        bool canSkipSequence,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> UpdateHeaderAsync(
        Guid applicationId,
        Guid actorId,
        UpdatePaymentApplicationHeaderRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> ReplaceDeductionsAsync(
        Guid applicationId,
        Guid actorId,
        ReplaceDeductionsRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> RecalculateAsync(
        Guid applicationId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationReadinessDto>> CheckReadinessAsync(
        Guid actorId,
        Guid applicationId,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> RequestReviewAsync(
        Guid applicationId,
        Guid actorId,
        RequestReviewRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> ApproveReviewAsync(
        Guid applicationId,
        Guid actorId,
        ReviewDecisionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> RejectReviewAsync(
        Guid applicationId,
        Guid actorId,
        ReviewDecisionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result> ApplyApprovalOutcomeAsync(
        Guid applicationId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> SubmitAsync(
        Guid applicationId,
        Guid actorId,
        SubmitPaymentApplicationRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> ReturnAsync(
        Guid applicationId,
        Guid actorId,
        ReturnPaymentApplicationRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> ReviseAsync(
        Guid applicationId,
        Guid actorId,
        RevisePaymentApplicationRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<PaymentApplicationDetailDto>> CancelAsync(
        Guid applicationId,
        Guid actorId,
        CancelPaymentApplicationRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<CertificateDto>> RecordCertificationAsync(
        Guid applicationId,
        Guid actorId,
        RecordCertificationRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<CertificateDto>> GetCertificateAsync(
        Guid actorId,
        Guid certificateId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<PaymentApplicationHistoryDto>>> GetHistoryAsync(
        Guid actorId,
        Guid applicationId,
        CancellationToken ct = default);
}
