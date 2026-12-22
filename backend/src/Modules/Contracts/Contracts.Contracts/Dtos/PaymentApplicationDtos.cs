using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record PaymentApplicationLineDto(
    Guid Id,
    Guid ApplicationId,
    Guid BoqItemId,
    Guid WorkPackageId,
    string UnitCode,
    decimal PreviousQty,
    decimal CurrentQty,
    decimal CumulativeQty,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Rate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PreviousAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CumulativeAmount,
    decimal BoqQty,
    bool OverBoq,
    bool ProgressVerified);

public sealed record PaymentApplicationDeductionDto(
    Guid Id,
    Guid ApplicationId,
    string DeductionType,
    string Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    Guid? ReferenceDocumentId,
    Guid? TaxCodeId);

public sealed record CertificateDifferenceDto(
    Guid Id,
    Guid CertificateId,
    string Scope,
    Guid? ApplicationLineId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SubmittedAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DifferenceAmount,
    string ReasonCode,
    string? Explanation,
    string DisputeStatus,
    Guid? ResolvedInApplicationId);

public sealed record CertificateDto(
    Guid Id,
    Guid ApplicationId,
    Guid ContractId,
    Guid ProjectId,
    string CertificateNumber,
    string? ExternalRef,
    DateOnly CertifiedDate,
    DateOnly ReceivedDate,
    DateOnly DueDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedWorkTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedVariationTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedGross,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedAdvanceRecovery,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedRetention,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedDeductions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedNet,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedVat,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedPayable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DifferenceGross,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DifferencePayable,
    Guid? CertifiedPdfFileId,
    Guid RecordedBy,
    IReadOnlyList<CertificateDifferenceDto>? Differences = null);

public sealed record PaymentApplicationSummaryDto(
    Guid Id,
    Guid ContractId,
    Guid ProjectId,
    string ApplicationNumber,
    int RevisionNo,
    int PeriodNo,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string Status,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? GrossAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? NetAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PayableAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DeductionsTotal,
    DateTimeOffset? SubmittedAt,
    DateOnly? ExpectedCertificationDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CertificateNumber,
    DateOnly? CertifiedDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertifiedPayable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertificateDifferenceGross,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CertificateDifferencePayable,
    uint RowVersion,
    Guid? ReceivableId = null,
    bool? ReceivableReceived = null,
    DateOnly? ReceivedDate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ReceivedAmountBase = null,
    string? CollectionState = null);

public sealed record PaymentApplicationListPageDto(
    IReadOnlyList<PaymentApplicationSummaryDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record PaymentApplicationDetailDto(
    Guid Id,
    Guid ContractId,
    Guid ProjectId,
    string ApplicationNumber,
    int RevisionNo,
    int PeriodNo,
    Guid MeasurementSheetId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string Status,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PeriodWorkTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VariationTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? GrossAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AdvanceRecoveryAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RetentionAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DeductionsTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? NetAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VatRatePct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VatAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PayableAmount,
    decimal CumulativeWorkToDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PreviousCertifiedGross,
    string CalcFormulaVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CalcInputsJson,
    DateTimeOffset CalcAt,
    Guid PreparedBy,
    Guid? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    DateTimeOffset? SubmittedAt,
    Guid? SubmittedBy,
    string? SubmissionChannel,
    DateOnly? ExpectedCertificationDate,
    string? ReturnedReason,
    Guid? ApprovalInstanceId,
    bool IsOverBoqAcknowledged,
    Guid? SupersedesId,
    uint RowVersion,
    IReadOnlyList<PaymentApplicationLineDto>? Lines = null,
    IReadOnlyList<PaymentApplicationDeductionDto>? Deductions = null,
    CertificateDto? Certificate = null,
    Guid? ReceivableId = null,
    bool? ReceivableReceived = null,
    DateOnly? ReceivedDate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ReceivedAmountBase = null,
    string? CollectionState = null);

public sealed record PaymentApplicationHistoryDto(
    Guid Id,
    Guid ApplicationId,
    string Action,
    Guid? ActorId,
    DateTimeOffset OccurredAt,
    string? PreviousStatus,
    string? NewStatus,
    string? Details);

public sealed record PaymentApplicationReadinessDto(
    IReadOnlyList<Guid> UnverifiedLineIds,
    IReadOnlyList<Guid> OverBoqLineIds,
    bool IsOverBoqAcknowledged,
    bool IsReadyForReview);

public sealed record CreateDeductionItemRequest(
    string DeductionType,
    string Description,
    decimal Amount,
    Guid? ReferenceDocumentId = null,
    Guid? TaxCodeId = null);

public sealed record CreatePaymentApplicationRequest(
    Guid MeasurementSheetId,
    bool SkipSequence = false,
    string? SkipSequenceReason = null,
    IReadOnlyList<CreateDeductionItemRequest>? Deductions = null);

public sealed record UpdatePaymentApplicationHeaderRequest(
    DateOnly? ExpectedCertificationDate = null,
    string? SubmissionChannel = null,
    bool? AcknowledgeOverBoq = null);

public sealed record ReplaceDeductionsRequest(
    IReadOnlyList<CreateDeductionItemRequest> Deductions);

public sealed record RequestReviewRequest(string? Note = null);

public sealed record ReviewDecisionRequest(string? Comment = null);

public sealed record SubmitPaymentApplicationRequest(
    string SubmissionChannel,
    DateOnly? ExpectedCertificationDate = null);

public sealed record ReturnPaymentApplicationRequest(string Reason);

public sealed record RevisePaymentApplicationRequest(string? Reason = null);

public sealed record CancelPaymentApplicationRequest(string? Reason = null);

public sealed record CertificateDifferenceInput(
    string Scope,
    Guid? ApplicationLineId,
    decimal SubmittedAmount,
    decimal CertifiedAmount,
    string ReasonCode,
    string? Explanation = null,
    string DisputeStatus = "disputed");

public sealed record RecordCertificationRequest(
    DateOnly CertifiedDate,
    DateOnly ReceivedDate,
    decimal CertifiedWorkTotal,
    decimal CertifiedVariationTotal,
    decimal CertifiedGross,
    decimal CertifiedAdvanceRecovery,
    decimal CertifiedRetention,
    decimal CertifiedDeductions,
    decimal CertifiedNet,
    decimal CertifiedVat,
    decimal CertifiedPayable,
    string? ExternalRef = null,
    Guid? CertifiedPdfFileId = null,
    IReadOnlyList<CertificateDifferenceInput>? Differences = null);
