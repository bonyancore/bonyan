using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Domain.Calculation;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Payment Application aggregate root (<c>contracts.payment_applications</c>, Spec 09 §4.12, §5.3).
/// Lifecycle: <c>draft -&gt; pending_review -&gt; reviewed -&gt; submitted -&gt; certified</c>
/// (plus reject, return/revise, and cancel).
/// </summary>
public sealed class PaymentApplication : ITenantScopedEntity, IAuditableEntity
{
    private static readonly string[] AllowedChannels = ["portal", "pdf", "excel", "hand"];

    private readonly List<PaymentApplicationLine> _lines = [];
    private readonly List<PaymentApplicationDeduction> _deductions = [];

    private PaymentApplication() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string ApplicationNumber { get; private set; } = string.Empty;
    public int RevisionNo { get; private set; }
    public int PeriodNo { get; private set; }
    public Guid MeasurementSheetId { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public ApplicationStatus Status { get; private set; }
    public string Currency { get; private set; } = "EGP";

    public decimal PeriodWorkTotal { get; private set; }
    public decimal VariationTotal { get; private set; }
    public decimal GrossAmount { get; private set; }
    public decimal AdvanceRecoveryAmount { get; private set; }
    public decimal RetentionAmount { get; private set; }
    public decimal DeductionsTotal { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal VatRatePct { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal PayableAmount { get; private set; }
    public decimal CumulativeWorkToDate { get; private set; }
    public decimal PreviousCertifiedGross { get; private set; }

    public string CalcFormulaVersion { get; private set; } = CertificateCalculator.FormulaVersion;
    public string CalcInputsJson { get; private set; } = "{}";
    public DateTimeOffset CalcAt { get; private set; }

    public Guid PreparedBy { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public string? SubmissionChannel { get; private set; }
    public DateOnly? ExpectedCertificationDate { get; private set; }
    public string? ReturnedReason { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public bool IsOverBoqAcknowledged { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public uint RowVersion { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public IReadOnlyCollection<PaymentApplicationLine> Lines => _lines.AsReadOnly();
    public IReadOnlyCollection<PaymentApplicationDeduction> Deductions => _deductions.AsReadOnly();
    public Certificate? Certificate { get; private set; }

    public static Result<PaymentApplication> CreateDraft(
        TenantId tenantId,
        Guid contractId,
        Guid projectId,
        string applicationNumber,
        int revisionNo,
        int periodNo,
        Guid measurementSheetId,
        DateOnly periodStart,
        DateOnly periodEnd,
        string currency,
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        decimal previousCertifiedGross,
        IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)> sheetLines,
        IReadOnlyList<CreateDeductionItemRequest>? deductionRequests,
        Guid actorId,
        DateTimeOffset now,
        Guid? explicitId = null,
        Guid? supersedesId = null)
    {
        if (contractId == Guid.Empty
            || projectId == Guid.Empty
            || string.IsNullOrWhiteSpace(applicationNumber)
            || periodNo <= 0)
        {
            return Result.Failure<PaymentApplication>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
        }

        var id = explicitId ?? Guid.CreateVersion7();
        var app = new PaymentApplication
        {
            Id = id,
            TenantId = tenantId,
            ContractId = contractId,
            ProjectId = projectId,
            ApplicationNumber = applicationNumber.Trim(),
            RevisionNo = revisionNo,
            PeriodNo = periodNo,
            MeasurementSheetId = measurementSheetId,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Status = ApplicationStatus.Draft,
            Currency = currency.Trim().ToUpperInvariant(),
            PreviousCertifiedGross = previousCertifiedGross,
            PreparedBy = actorId,
            IsOverBoqAcknowledged = false,
            SupersedesId = supersedesId,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };

        var dedResult = app.SetDeductionsInternal(deductionRequests);
        if (dedResult.IsFailure)
        {
            return Result.Failure<PaymentApplication>(dedResult.Error);
        }

        var calcRes = app.RebuildLinesAndRecalculateInternal(
            terms, advanceOutstanding, retentionHeldToDate, sheetLines, now);
        if (calcRes.IsFailure)
        {
            return Result.Failure<PaymentApplication>(calcRes.Error);
        }

        return Result.Success(app);
    }

    public Result UpdateHeader(
        DateOnly? expectedCertificationDate,
        string? submissionChannel,
        bool? acknowledgeOverBoq,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Draft)
        {
            return FrozenError();
        }

        if (submissionChannel is not null)
        {
            var normalized = submissionChannel.Trim().ToLowerInvariant();
            if (!AllowedChannels.Contains(normalized, StringComparer.Ordinal))
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
            }

            SubmissionChannel = normalized;
        }

        if (expectedCertificationDate.HasValue)
        {
            ExpectedCertificationDate = expectedCertificationDate;
        }

        if (acknowledgeOverBoq.HasValue)
        {
            IsOverBoqAcknowledged = acknowledgeOverBoq.Value;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result ReplaceDeductions(
        IReadOnlyList<CreateDeductionItemRequest> deductions,
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Draft)
        {
            return FrozenError();
        }

        var setRes = SetDeductionsInternal(deductions);
        if (setRes.IsFailure)
        {
            return setRes;
        }

        var calcRes = RunCalculatorInternal(terms, advanceOutstanding, retentionHeldToDate, now);
        if (calcRes.IsFailure)
        {
            return calcRes;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Recalculate(
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)> sheetLines,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Draft)
        {
            return FrozenError();
        }

        var calcRes = RebuildLinesAndRecalculateInternal(
            terms, advanceOutstanding, retentionHeldToDate, sheetLines, now);
        if (calcRes.IsFailure)
        {
            return calcRes;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public PaymentApplicationReadinessDto CheckReadiness()
    {
        var unverified = _lines
            .Where(l => l.CurrentQty > 0m && !l.ProgressVerified)
            .Select(l => l.Id)
            .ToArray();

        var overBoq = _lines
            .Where(l => l.OverBoq)
            .Select(l => l.Id)
            .ToArray();

        var ready = unverified.Length == 0 && (overBoq.Length == 0 || IsOverBoqAcknowledged);
        return new PaymentApplicationReadinessDto(unverified, overBoq, IsOverBoqAcknowledged, ready);
    }

    public Result RequestReview(Guid actorId, DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Draft)
        {
            return InvalidTransition();
        }

        var guard = ValidateSubmissionGuards();
        if (guard.IsFailure)
        {
            return guard;
        }

        Status = ApplicationStatus.PendingReview;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public void AttachApprovalInstance(Guid approvalInstanceId)
    {
        ApprovalInstanceId = approvalInstanceId;
    }

    public Result ApproveReview(Guid approverId, DateTimeOffset now)
    {
        if (Status == ApplicationStatus.Reviewed)
        {
            return Result.Success(); // idempotent outcome handling
        }

        if (Status != ApplicationStatus.PendingReview)
        {
            return InvalidTransition();
        }

        // BR-CON-14 / BR-X-07: preparer cannot approve their own application
        if (approverId == PreparedBy)
        {
            return Result.Failure(Error.Forbidden(
                ContractsErrorCodes.SelfApprovalNotAllowed,
                ContractsErrorCodes.English(ContractsErrorCodes.SelfApprovalNotAllowed)));
        }

        Status = ApplicationStatus.Reviewed;
        ReviewedBy = approverId;
        ReviewedAt = now;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = approverId;
        RowVersion++;
        return Result.Success();
    }

    public Result RejectReview(Guid approverId, string? reason, DateTimeOffset now)
    {
        if (Status == ApplicationStatus.Draft)
        {
            return Result.Success(); // idempotent outcome handling
        }

        if (Status != ApplicationStatus.PendingReview)
        {
            return InvalidTransition();
        }

        Status = ApplicationStatus.Draft;
        ReturnedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = approverId;
        RowVersion++;
        return Result.Success();
    }

    public Result<PaymentApplicationSubmittedV1> Submit(
        string submissionChannel,
        DateOnly? expectedCertificationDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Reviewed)
        {
            return Result.Failure<PaymentApplicationSubmittedV1>(InvalidTransition().Error);
        }

        var normalizedChannel = submissionChannel?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedChannels.Contains(normalizedChannel, StringComparer.Ordinal))
        {
            return Result.Failure<PaymentApplicationSubmittedV1>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
        }

        var guard = ValidateSubmissionGuards();
        if (guard.IsFailure)
        {
            return Result.Failure<PaymentApplicationSubmittedV1>(guard.Error);
        }

        // Spec 09 §5.3: recalculation must equal stored values
        var replay = CertificateCalculator.RecalculateFromSnapshot(CalcInputsJson, CalcFormulaVersion);
        if (replay.IsFailure
            || replay.Value.Gross != GrossAmount
            || replay.Value.Net != NetAmount
            || replay.Value.Payable != PayableAmount)
        {
            return Result.Failure<PaymentApplicationSubmittedV1>(Error.Conflict(
                ContractsErrorCodes.ApplicationChangedSinceReview,
                ContractsErrorCodes.English(ContractsErrorCodes.ApplicationChangedSinceReview)));
        }

        SubmissionChannel = normalizedChannel;
        ExpectedCertificationDate = expectedCertificationDate ?? ExpectedCertificationDate;
        Status = ApplicationStatus.Submitted;
        SubmittedAt = now;
        SubmittedBy = actorId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;

        var byWp = _lines
            .GroupBy(l => l.WorkPackageId)
            .Select(g => new WorkPackageAmountV1(g.Key, Math.Round(g.Sum(x => x.CurrentAmount), 4, MidpointRounding.AwayFromZero)))
            .ToArray();

        return Result.Success(new PaymentApplicationSubmittedV1(
            Id,
            ContractId,
            ProjectId,
            ApplicationNumber,
            RevisionNo,
            PeriodEnd,
            GrossAmount,
            NetAmount,
            PayableAmount,
            ExpectedCertificationDate,
            byWp));
    }

    public Result ReturnFromClient(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Submitted)
        {
            return InvalidTransition();
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
        }

        Status = ApplicationStatus.Returned;
        ReturnedReason = reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result<PaymentApplication> CreateRevision(
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)> sheetLines,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ApplicationStatus.Returned)
        {
            return Result.Failure<PaymentApplication>(Error.Conflict(
                ContractsErrorCodes.NotReturned,
                ContractsErrorCodes.English(ContractsErrorCodes.NotReturned)));
        }

        var dedReqs = _deductions
            .Select(d => new CreateDeductionItemRequest(
                d.DeductionType.ToDbString(),
                d.Description,
                d.Amount,
                d.ReferenceDocumentId,
                d.TaxCodeId))
            .ToArray();

        return CreateDraft(
            TenantId,
            ContractId,
            ProjectId,
            ApplicationNumber,
            RevisionNo + 1,
            PeriodNo,
            MeasurementSheetId,
            PeriodStart,
            PeriodEnd,
            Currency,
            terms,
            advanceOutstanding,
            retentionHeldToDate,
            PreviousCertifiedGross,
            sheetLines,
            dedReqs,
            actorId,
            now,
            supersedesId: Id);
    }

    public Result Cancel(Guid actorId, DateTimeOffset now)
    {
        if (Status is not (ApplicationStatus.Draft or ApplicationStatus.PendingReview or ApplicationStatus.Reviewed))
        {
            return InvalidTransition();
        }

        Status = ApplicationStatus.Cancelled;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result<PaymentApplicationCertifiedV1> RecordCertification(
        string certificateNumber,
        int paymentTermsDays,
        RecordCertificationRequest request,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Certificate is not null || Status is ApplicationStatus.Certified or ApplicationStatus.Invoiced
            or ApplicationStatus.PartiallyCollected or ApplicationStatus.Collected)
        {
            return Result.Failure<PaymentApplicationCertifiedV1>(Error.Conflict(
                ContractsErrorCodes.AlreadyCertified,
                ContractsErrorCodes.English(ContractsErrorCodes.AlreadyCertified)));
        }

        if (Status != ApplicationStatus.Submitted)
        {
            return Result.Failure<PaymentApplicationCertifiedV1>(InvalidTransition().Error);
        }

        var differenceGross = Math.Round(GrossAmount - request.CertifiedGross, 4, MidpointRounding.AwayFromZero);
        var differencePayable = Math.Round(PayableAmount - request.CertifiedPayable, 4, MidpointRounding.AwayFromZero);

        var hasDiff = differenceGross != 0m || differencePayable != 0m;
        if (hasDiff && (request.Differences is null || request.Differences.Count == 0))
        {
            return Result.Failure<PaymentApplicationCertifiedV1>(Error.Validation(
                ContractsErrorCodes.CertificateDifferenceMissing,
                ContractsErrorCodes.English(ContractsErrorCodes.CertificateDifferenceMissing)));
        }

        var certId = Guid.CreateVersion7();
        var dueDate = request.CertifiedDate.AddDays(Math.Max(0, paymentTermsDays));

        var cert = Certificate.Create(
            certId,
            TenantId,
            Id,
            ContractId,
            ProjectId,
            certificateNumber,
            request.ExternalRef,
            request.CertifiedDate,
            request.ReceivedDate,
            dueDate,
            request.CertifiedWorkTotal,
            request.CertifiedVariationTotal,
            request.CertifiedGross,
            request.CertifiedAdvanceRecovery,
            request.CertifiedRetention,
            request.CertifiedDeductions,
            request.CertifiedNet,
            request.CertifiedVat,
            request.CertifiedPayable,
            differenceGross,
            differencePayable,
            request.CertifiedPdfFileId,
            actorId);

        if (request.Differences is { Count: > 0 })
        {
            foreach (var diffInput in request.Differences)
            {
                if (!ContractEnumExtensions.TryParseDifferenceScope(diffInput.Scope, out var scope)
                    || !ContractEnumExtensions.TryParseDifferenceReason(diffInput.ReasonCode, out var reason)
                    || !ContractEnumExtensions.TryParseDisputeStatus(diffInput.DisputeStatus, out var disputeStatus))
                {
                    return Result.Failure<PaymentApplicationCertifiedV1>(Error.Validation(
                        ContractsErrorCodes.HeaderInvalid,
                        ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
                }

                cert.AddDifference(CertificateDifference.Create(
                    TenantId,
                    certId,
                    scope,
                    diffInput.ApplicationLineId,
                    diffInput.SubmittedAmount,
                    diffInput.CertifiedAmount,
                    reason,
                    diffInput.Explanation,
                    disputeStatus));
            }

            // BR-CON-17: sum of gross-related differences must equal difference_gross when gross differs
            if (differenceGross != 0m)
            {
                var grossDiffSum = cert.Differences
                    .Where(d => d.IsGrossRelated)
                    .Sum(d => d.DifferenceAmount);

                if (grossDiffSum != differenceGross)
                {
                    return Result.Failure<PaymentApplicationCertifiedV1>(Error.Validation(
                        ContractsErrorCodes.DifferenceSumMismatch,
                        ContractsErrorCodes.English(ContractsErrorCodes.DifferenceSumMismatch)));
                }
            }
        }

        Certificate = cert;
        Status = ApplicationStatus.Certified;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;

        // Scale work-package breakdown proportionally to certified gross if gross > 0
        var ratio = GrossAmount > 0m ? cert.CertifiedGross / GrossAmount : 0m;
        var byWp = _lines
            .GroupBy(l => l.WorkPackageId)
            .Select(g => new WorkPackageAmountV1(
                g.Key,
                Math.Round(g.Sum(x => x.CurrentAmount) * ratio, 4, MidpointRounding.AwayFromZero)))
            .ToArray();

        return Result.Success(new PaymentApplicationCertifiedV1(
            Id,
            certId,
            ContractId,
            ProjectId,
            cert.CertifiedGross,
            cert.CertifiedRetention,
            cert.CertifiedAdvanceRecovery,
            cert.CertifiedNet,
            cert.CertifiedVat,
            cert.CertifiedPayable,
            cert.CertifiedDate,
            cert.DueDate,
            Currency,
            byWp));
    }

    private Result ValidateSubmissionGuards()
    {
        if (_lines.Any(l => l.CurrentQty > 0m && !l.ProgressVerified))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.ProgressNotVerified,
                ContractsErrorCodes.English(ContractsErrorCodes.ProgressNotVerified)));
        }

        if (_lines.Any(l => l.OverBoq) && !IsOverBoqAcknowledged)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.OverBoqNotAcknowledged,
                ContractsErrorCodes.English(ContractsErrorCodes.OverBoqNotAcknowledged)));
        }

        return Result.Success();
    }

    private Result SetDeductionsInternal(IReadOnlyList<CreateDeductionItemRequest>? requests)
    {
        _deductions.Clear();
        if (requests is null || requests.Count == 0)
        {
            DeductionsTotal = 0m;
            return Result.Success();
        }

        foreach (var req in requests)
        {
            if (!ContractEnumExtensions.TryParseDeductionType(req.DeductionType, out var dedType)
                || string.IsNullOrWhiteSpace(req.Description)
                || req.Amount <= 0m)
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
            }

            _deductions.Add(PaymentApplicationDeduction.Create(
                TenantId, Id, dedType, req.Description, req.Amount, req.ReferenceDocumentId, req.TaxCodeId));
        }

        DeductionsTotal = _deductions.Sum(d => d.Amount);
        return Result.Success();
    }

    private Result RebuildLinesAndRecalculateInternal(
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)> sheetLines,
        DateTimeOffset now)
    {
        _lines.Clear();
        var valuations = new List<CertificateLineValuation>(sheetLines.Count);

        foreach (var (measurement, boq) in sheetLines)
        {
            if (!boq.WorkPackageId.HasValue)
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.BoqItemUnmapped,
                    ContractsErrorCodes.English(ContractsErrorCodes.BoqItemUnmapped)));
            }

            var lineRes = CertificateCalculator.CalculateLine(new CertificateLineInput(
                boq.Id,
                boq.UnitCode ?? measurement.UnitCode,
                measurement.PreviousQty,
                measurement.CurrentQty,
                boq.CurrentRate,
                boq.CurrentQty));

            if (lineRes.IsFailure)
            {
                return Result.Failure(lineRes.Error);
            }

            valuations.Add(lineRes.Value);
            _lines.Add(PaymentApplicationLine.Create(
                TenantId,
                Id,
                boq.WorkPackageId.Value,
                lineRes.Value,
                measurement.IsVerified));
        }

        var workTotalRes = CertificateCalculator.ComputePeriodWorkTotal(valuations, terms.CertificateRoundingScale);
        if (workTotalRes.IsFailure)
        {
            return Result.Failure(workTotalRes.Error);
        }

        PeriodWorkTotal = workTotalRes.Value;
        VariationTotal = 0m;
        CumulativeWorkToDate = Math.Round(_lines.Sum(l => l.CumulativeAmount), 4, MidpointRounding.AwayFromZero);

        return RunCalculatorInternal(terms, advanceOutstanding, retentionHeldToDate, now);
    }

    private Result RunCalculatorInternal(
        ContractVersion terms,
        decimal advanceOutstanding,
        decimal retentionHeldToDate,
        DateTimeOffset now)
    {
        var capRemainingRes = CertificateCalculator.ComputeRetentionCapRemaining(
            terms.ContractValue,
            terms.RetentionCapPct,
            retentionHeldToDate,
            terms.CertificateRoundingScale);

        if (capRemainingRes.IsFailure)
        {
            return Result.Failure(capRemainingRes.Error);
        }

        var calcRes = CertificateCalculator.Calculate(new CertificateCalculationInput(
            PeriodWorkTotal,
            VariationTotal,
            terms.AdvanceRecoveryPct,
            advanceOutstanding,
            terms.RetentionPct,
            capRemainingRes.Value,
            DeductionsTotal,
            terms.VatRatePct,
            terms.CertificateRoundingScale,
            Currency));

        if (calcRes.IsFailure)
        {
            return Result.Failure(calcRes.Error);
        }

        var c = calcRes.Value;
        GrossAmount = c.Gross;
        AdvanceRecoveryAmount = c.AdvanceRecovery;
        RetentionAmount = c.Retention;
        DeductionsTotal = c.DeductionsTotal;
        NetAmount = c.Net;
        VatRatePct = terms.VatRatePct;
        VatAmount = c.Vat;
        PayableAmount = c.Payable;
        CalcFormulaVersion = c.FormulaVersion;
        CalcInputsJson = c.CalcInputsJson;
        CalcAt = now;

        return Result.Success();
    }

    private static Result FrozenError() =>
        Result.Failure(Error.Conflict(
            ContractsErrorCodes.ApplicationFrozen,
            ContractsErrorCodes.English(ContractsErrorCodes.ApplicationFrozen)));

    private static Result InvalidTransition() =>
        Result.Failure(Error.Conflict(
            ContractsErrorCodes.InvalidTransition,
            ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
}
