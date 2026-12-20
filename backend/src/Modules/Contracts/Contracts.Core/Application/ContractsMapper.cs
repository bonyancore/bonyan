using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;

namespace Construction.Contracts.Core.Application;

/// <summary>
/// Maps Contracts domain entities to DTOs while enforcing <c>BR-CON-28</c> money-field omission
/// when <paramref name="includeAmounts"/> is false.
/// </summary>
public static class ContractsMapper
{
    public static ContractSummaryDto ToSummaryDto(this ClientContract contract, bool includeAmounts) =>
        new(
            contract.Id,
            contract.ContractNumber,
            contract.ProjectId,
            contract.ClientPartyId,
            contract.Title,
            contract.ContractType.ToDbString(),
            contract.Status.ToDbString(),
            contract.Currency,
            includeAmounts ? contract.OriginalContractValue : null,
            includeAmounts ? contract.CurrentContractValue : null,
            contract.SignedDate,
            new DateTimeOffset(DateTime.SpecifyKind(contract.CreatedAt, DateTimeKind.Utc)),
            contract.RowVersion);

    public static ContractVersionDto ToDto(this ContractVersion version, bool includeAmounts) =>
        new(
            version.Id,
            version.ContractId,
            version.Version,
            version.SupersedesId,
            version.IsCurrent,
            version.ChangeReason,
            version.Status,
            includeAmounts ? version.ContractValue : null,
            version.StartDate,
            version.CompletionDate,
            version.DefectsLiabilityMonths,
            version.PaymentTermsDays,
            version.ApplicationCycleDay,
            includeAmounts ? version.AdvancePct : null,
            includeAmounts ? version.AdvanceRecoveryPct : null,
            includeAmounts ? version.RetentionPct : null,
            includeAmounts ? version.RetentionCapPct : null,
            version.VatTaxCodeId,
            includeAmounts ? version.VatRatePct : null,
            version.CertificateRoundingScale,
            includeAmounts ? version.LatePenaltyPctPerWeek : null,
            includeAmounts ? version.LatePenaltyCapPct : null,
            includeAmounts ? version.VoCumulativeAlertPct : null,
            version.SignedAt,
            version.SignedBy,
            version.TermsJson,
            version.RowVersion,
            version.RetentionReleaseRules.Count > 0
                ? version.RetentionReleaseRules
                    .OrderBy(r => r.Stage)
                    .Select(r => new ContractRetentionReleaseRuleDto(
                        r.Id,
                        r.Stage.ToDbString(),
                        includeAmounts ? r.ReleasePctOfHeld : 0m,
                        r.RequiresNoOpenCriticalPunch,
                        r.DlpMonthsAfter))
                    .ToArray()
                : null);

    public static ContractDetailDto ToDetailDto(this ClientContract contract, bool includeAmounts)
    {
        var versions = contract.Versions
            .OrderBy(v => v.Version)
            .Select(v => v.ToDto(includeAmounts))
            .ToArray();

        var current = contract.CurrentVersionId.HasValue
            ? versions.FirstOrDefault(v => v.Id == contract.CurrentVersionId.Value)
            : versions.LastOrDefault();

        return new ContractDetailDto(
            contract.Id,
            contract.ContractNumber,
            contract.ProjectId,
            contract.ClientPartyId,
            contract.Title,
            contract.ContractType.ToDbString(),
            contract.Status.ToDbString(),
            contract.CurrentVersionId,
            contract.ExternalRef,
            contract.Currency,
            contract.SignedDate,
            contract.ClosedDate,
            includeAmounts ? contract.OriginalContractValue : null,
            includeAmounts ? contract.CurrentContractValue : null,
            contract.ImportBatchId,
            current,
            versions,
            contract.RowVersion);
    }

    public static BoqItemDto ToDto(this BoqItem item, bool includeAmounts) =>
        new(
            item.Id,
            item.ContractId,
            item.ParentId,
            item.ItemNo,
            item.Kind.ToDbString(),
            item.DescriptionAr,
            item.DescriptionEn,
            item.UnitCode,
            item.OriginalQty,
            item.CurrentQty,
            includeAmounts ? item.OriginalRate : null,
            includeAmounts ? item.CurrentRate : null,
            includeAmounts ? item.OriginalAmount : null,
            includeAmounts ? item.CurrentAmount : null,
            item.WorkPackageId,
            item.CostCodeId,
            item.SortOrder,
            item.ImportBatchId,
            item.RowVersion);

    public static IReadOnlyList<BoqTreeNodeDto> BuildTree(
        IEnumerable<BoqItem> items,
        bool includeAmounts)
    {
        var ordered = items
            .Where(i => !i.IsDeleted)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.ItemNo, StringComparer.Ordinal)
            .ToList();

        var byParent = ordered.ToLookup(i => i.ParentId);

        List<BoqTreeNodeDto> BuildChildren(Guid? parentId) =>
            byParent[parentId]
                .Select(item => new BoqTreeNodeDto(
                    item.ToDto(includeAmounts),
                    BuildChildren(item.Id)))
                .ToList();

        return BuildChildren(null);
    }

    public static MeasurementLineDto ToDto(
        this MeasurementLine line,
        BoqItem? boqItem = null) =>
        new(
            line.Id,
            line.SheetId,
            line.BoqItemId,
            boqItem?.ItemNo ?? string.Empty,
            boqItem?.DescriptionAr,
            boqItem?.DescriptionEn,
            line.UnitCode,
            line.PreviousQty,
            line.CurrentQty,
            line.CumulativeQty,
            line.SuggestedQty,
            line.SourceFactIds,
            line.IsCorrection,
            line.CorrectionReason,
            line.IsVerified,
            line.OverBoq,
            line.Notes,
            line.RowVersion);

    public static MeasurementSheetDto ToDto(
        this MeasurementSheet sheet,
        IReadOnlyDictionary<Guid, BoqItem>? boqLookup = null,
        bool includeLines = false) =>
        new(
            sheet.Id,
            sheet.TenantId.Value,
            sheet.ContractId,
            sheet.SheetNumber,
            sheet.PeriodNo,
            sheet.PeriodStart,
            sheet.PeriodEnd,
            sheet.Status.ToDbString(),
            sheet.VerifiedBy,
            sheet.VerifiedAt,
            sheet.LockedByApplicationId,
            sheet.RowVersion,
            includeLines
                ? sheet.Lines
                    .Select(l => l.ToDto(boqLookup is not null && boqLookup.TryGetValue(l.BoqItemId, out var b) ? b : null))
                    .ToArray()
                : null);

    public static MeasurementSheetRevisionDto ToDto(this MeasurementSheetRevision revision) =>
        new(
            revision.Id,
            revision.SheetId,
            revision.Action,
            revision.ActorId,
            revision.OccurredAt,
            revision.PreviousStatus,
            revision.NewStatus,
            revision.Details);

    public static PaymentApplicationLineDto ToDto(this PaymentApplicationLine line, bool includeAmounts) =>
        new(
            line.Id,
            line.ApplicationId,
            line.BoqItemId,
            line.WorkPackageId,
            line.UnitCode,
            line.PreviousQty,
            line.CurrentQty,
            line.CumulativeQty,
            includeAmounts ? line.Rate : null,
            includeAmounts ? line.PreviousAmount : null,
            includeAmounts ? line.CurrentAmount : null,
            includeAmounts ? line.CumulativeAmount : null,
            line.BoqQty,
            line.OverBoq,
            line.ProgressVerified);

    public static PaymentApplicationDeductionDto ToDto(this PaymentApplicationDeduction deduction, bool includeAmounts) =>
        new(
            deduction.Id,
            deduction.ApplicationId,
            deduction.DeductionType.ToDbString(),
            deduction.Description,
            includeAmounts ? deduction.Amount : null,
            deduction.ReferenceDocumentId,
            deduction.TaxCodeId);

    public static CertificateDifferenceDto ToDto(this CertificateDifference diff, bool includeAmounts) =>
        new(
            diff.Id,
            diff.CertificateId,
            diff.Scope.ToDbString(),
            diff.ApplicationLineId,
            includeAmounts ? diff.SubmittedAmount : null,
            includeAmounts ? diff.CertifiedAmount : null,
            includeAmounts ? diff.DifferenceAmount : null,
            diff.ReasonCode.ToDbString(),
            diff.Explanation,
            diff.DisputeStatus.ToDbString(),
            diff.ResolvedInApplicationId);

    public static CertificateDto ToDto(this Certificate cert, bool includeAmounts, bool includeDifferences = true) =>
        new(
            cert.Id,
            cert.ApplicationId,
            cert.ContractId,
            cert.ProjectId,
            cert.CertificateNumber,
            cert.ExternalRef,
            cert.CertifiedDate,
            cert.ReceivedDate,
            cert.DueDate,
            includeAmounts ? cert.CertifiedWorkTotal : null,
            includeAmounts ? cert.CertifiedVariationTotal : null,
            includeAmounts ? cert.CertifiedGross : null,
            includeAmounts ? cert.CertifiedAdvanceRecovery : null,
            includeAmounts ? cert.CertifiedRetention : null,
            includeAmounts ? cert.CertifiedDeductions : null,
            includeAmounts ? cert.CertifiedNet : null,
            includeAmounts ? cert.CertifiedVat : null,
            includeAmounts ? cert.CertifiedPayable : null,
            includeAmounts ? cert.DifferenceGross : null,
            includeAmounts ? cert.DifferencePayable : null,
            cert.CertifiedPdfFileId,
            cert.RecordedBy,
            includeDifferences ? cert.Differences.Select(d => d.ToDto(includeAmounts)).ToArray() : null);

    public static PaymentApplicationHistoryDto ToDto(this PaymentApplicationHistory history) =>
        new(
            history.Id,
            history.ApplicationId,
            history.Action,
            history.ActorId,
            history.OccurredAt,
            history.PreviousStatus,
            history.NewStatus,
            history.Details);

    private static string? CollectionState(PaymentApplicationReceivableInfo? receivable) =>
        receivable is null
            ? null
            : receivable.Received
                ? "collected"
                : (receivable.ReceivedAmountBase ?? 0m) > 0m
                    ? "partially_collected"
                    : "outstanding";

    public static PaymentApplicationSummaryDto ToSummaryDto(
        this PaymentApplication app,
        bool includeAmounts,
        PaymentApplicationReceivableInfo? receivable = null) =>
        new(
            app.Id,
            app.ContractId,
            app.ProjectId,
            app.ApplicationNumber,
            app.RevisionNo,
            app.PeriodNo,
            app.PeriodStart,
            app.PeriodEnd,
            app.Status.ToDbString(),
            app.Currency,
            includeAmounts ? app.GrossAmount : null,
            includeAmounts ? app.NetAmount : null,
            includeAmounts ? app.PayableAmount : null,
            includeAmounts ? app.DeductionsTotal : null,
            app.SubmittedAt,
            app.ExpectedCertificationDate,
            app.Certificate?.CertificateNumber,
            app.Certificate?.CertifiedDate,
            includeAmounts ? app.Certificate?.CertifiedPayable : null,
            includeAmounts ? app.Certificate?.DifferenceGross : null,
            includeAmounts ? app.Certificate?.DifferencePayable : null,
            app.RowVersion,
            receivable?.ReceivableId,
            receivable is null ? null : receivable.Received,
            receivable?.ReceivedDate,
            includeAmounts ? receivable?.ReceivedAmountBase : null,
            CollectionState(receivable));

    public static PaymentApplicationDetailDto ToDetailDto(
        this PaymentApplication app,
        bool includeAmounts,
        bool includeDetails = true,
        PaymentApplicationReceivableInfo? receivable = null) =>
        new(
            app.Id,
            app.ContractId,
            app.ProjectId,
            app.ApplicationNumber,
            app.RevisionNo,
            app.PeriodNo,
            app.MeasurementSheetId,
            app.PeriodStart,
            app.PeriodEnd,
            app.Status.ToDbString(),
            app.Currency,
            includeAmounts ? app.PeriodWorkTotal : null,
            includeAmounts ? app.VariationTotal : null,
            includeAmounts ? app.GrossAmount : null,
            includeAmounts ? app.AdvanceRecoveryAmount : null,
            includeAmounts ? app.RetentionAmount : null,
            includeAmounts ? app.DeductionsTotal : null,
            includeAmounts ? app.NetAmount : null,
            includeAmounts ? app.VatRatePct : null,
            includeAmounts ? app.VatAmount : null,
            includeAmounts ? app.PayableAmount : null,
            app.CumulativeWorkToDate,
            includeAmounts ? app.PreviousCertifiedGross : null,
            app.CalcFormulaVersion,
            includeAmounts ? app.CalcInputsJson : null,
            app.CalcAt,
            app.PreparedBy,
            app.ReviewedBy,
            app.ReviewedAt,
            app.SubmittedAt,
            app.SubmittedBy,
            app.SubmissionChannel,
            app.ExpectedCertificationDate,
            app.ReturnedReason,
            app.ApprovalInstanceId,
            app.IsOverBoqAcknowledged,
            app.SupersedesId,
            app.RowVersion,
            includeDetails ? app.Lines.Select(l => l.ToDto(includeAmounts)).ToArray() : null,
            includeDetails ? app.Deductions.Select(d => d.ToDto(includeAmounts)).ToArray() : null,
            includeDetails && app.Certificate is not null ? app.Certificate.ToDto(includeAmounts) : null,
            receivable?.ReceivableId,
            receivable is null ? null : receivable.Received,
            receivable?.ReceivedDate,
            includeAmounts ? receivable?.ReceivedAmountBase : null,
            CollectionState(receivable));

    public static RetentionReleaseDto ToDto(
        this RetentionRelease release,
        bool includeAmounts,
        Construction.Contracts.Contracts.RetentionReleaseReceivableInfo? receivable = null) =>
        new(
            release.Id,
            release.ContractId,
            release.ProjectId,
            release.ReleaseNumber,
            release.Stage.ToDbString(),
            includeAmounts ? release.RequestedAmount : null,
            includeAmounts ? release.ApprovedAmount : null,
            release.Status.ToDbString(),
            release.GateSnapshotJson,
            release.ExpectedReceiptDate,
            release.ApprovalInstanceId,
            release.RequestedBy,
            release.RequestedAt,
            release.DecidedBy,
            release.DecidedAt,
            release.DecisionReason,
            release.Note,
            release.RowVersion,
            receivable?.ReceivableId,
            receivable is null ? null : receivable.Received,
            receivable?.ReceivedDate,
            includeAmounts ? receivable?.ReceivedAmountBase : null,
            receivable is null ? null : receivable.Received ? "collected" : "outstanding");

    public static RetentionLedgerEntryDto ToDto(this RetentionLedgerEntry entry, bool includeAmounts) =>
        new(
            entry.Id,
            entry.ContractId,
            entry.EntryType.ToDbString(),
            includeAmounts ? entry.Amount : null,
            includeAmounts ? entry.BalanceAfter : null,
            entry.ApplicationId,
            entry.ReleaseId,
            entry.EntryDate,
            entry.ReversesEntryId,
            new DateTimeOffset(DateTime.SpecifyKind(entry.CreatedAt, DateTimeKind.Utc)),
            entry.CreatedBy);

    public static GuaranteeDto ToDto(this Guarantee guarantee, bool includeAmounts) =>
        new(
            guarantee.Id,
            guarantee.GuaranteeNumber,
            guarantee.ContractId,
            guarantee.ProjectId,
            guarantee.GuaranteeType.ToDbString(),
            guarantee.BankPartyId,
            guarantee.BankRef,
            includeAmounts ? guarantee.Amount : null,
            guarantee.Currency,
            guarantee.IssueDate,
            guarantee.ExpiryDate,
            guarantee.Status.ToDbString(),
            guarantee.ReducesWithAdvance,
            includeAmounts ? guarantee.CurrentAmount : null,
            guarantee.RenewedFromId,
            guarantee.ReleaseDate,
            guarantee.AlertSent30,
            guarantee.AlertSent7,
            guarantee.FileId,
            guarantee.CreatedBy,
            guarantee.CreatedAt,
            guarantee.RowVersion);
}
