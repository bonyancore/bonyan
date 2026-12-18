using System.Diagnostics.CodeAnalysis;

namespace Construction.Contracts.Core.Domain;

public enum ContractType
{
    Measure = 1,
    LumpSum = 2,
    CostPlus = 3,
    DesignBuild = 4
}

public enum ContractStatus
{
    Draft = 1,
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Matches domain terminology from Spec 09.")]
    Signed = 2,
    Active = 3,
    Suspended = 4,
    Completed = 5,
    Terminated = 6,
    Closed = 7
}

public enum BoqItemKind
{
    Group = 1,
    Item = 2,
    Provisional = 3,
    Daywork = 4
}

public enum MeasurementStatus
{
    Draft = 1,
    Verified = 2,
    Locked = 3
}

public enum ApplicationStatus
{
    Draft = 1,
    PendingReview = 2,
    Reviewed = 3,
    Submitted = 4,
    Returned = 5,
    Certified = 6,
    Invoiced = 7,
    PartiallyCollected = 8,
    Collected = 9,
    Cancelled = 10
}

public enum DeductionType
{
    Penalty = 1,
    ClientSuppliedMaterial = 2,
    Insurance = 3,
    StampDuty = 4,
    Withholding = 5,
    BackChargeClient = 6,
    Other = 7
}

public enum DifferenceScope
{
    Line = 1,
    Variation = 2,
    Advance = 3,
    Retention = 4,
    Deduction = 5,
    Vat = 6,
    Other = 7
}

public enum DifferenceReason
{
    QuantityNotAccepted = 1,
    RateDispute = 2,
    WorkNotInspected = 3,
    MissingDocuments = 4,
    VariationNotAccepted = 5,
    ArithmeticCorrection = 6,
    DeductionAdded = 7,
    Other = 8
}

public enum DisputeStatus
{
    Accepted = 1,
    Disputed = 2,
    Resolved = 3,
    WrittenOff = 4
}

public enum RetentionReleaseStage
{
    PreliminaryHandover = 1,
    FinalHandover = 2,
    AfterDlp = 3
}

public enum RetentionLedgerEntryType
{
    Held = 1,
    Released = 2,
    Reversal = 3
}

public enum RetentionReleaseStatus
{
    Requested = 1,
    Approved = 2,
    Invoiced = 3,
    Collected = 4,
    Rejected = 5,
    Cancelled = 6
}

public enum CloseoutHandoverType
{
    Preliminary = 1,
    Final = 2
}

public enum GuaranteeType
{
    Performance = 1,
    AdvancePayment = 2,
    RetentionBond = 3,
    Other = 4
}

public enum GuaranteeStatus
{
    Active = 1,
    Expiring = 2,
    Renewed = 3,
    Expired = 4,
    Released = 5,
    Called = 6
}

public static class ContractEnumExtensions
{
    public static string ToDbString(this ContractType value) => value switch
    {
        ContractType.Measure => "measure",
        ContractType.LumpSum => "lump_sum",
        ContractType.CostPlus => "cost_plus",
        ContractType.DesignBuild => "design_build",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseContractType(string? raw, out ContractType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "measure":
                value = ContractType.Measure;
                return true;
            case "lump_sum":
                value = ContractType.LumpSum;
                return true;
            case "cost_plus":
                value = ContractType.CostPlus;
                return true;
            case "design_build":
                value = ContractType.DesignBuild;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static bool IsSupportedInR1(this ContractType value) =>
        value is ContractType.Measure or ContractType.LumpSum;

    public static string ToDbString(this ContractStatus value) => value switch
    {
        ContractStatus.Draft => "draft",
        ContractStatus.Signed => "signed",
        ContractStatus.Active => "active",
        ContractStatus.Suspended => "suspended",
        ContractStatus.Completed => "completed",
        ContractStatus.Terminated => "terminated",
        ContractStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseContractStatus(string? raw, out ContractStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "draft":
                value = ContractStatus.Draft;
                return true;
            case "signed":
                value = ContractStatus.Signed;
                return true;
            case "active":
                value = ContractStatus.Active;
                return true;
            case "suspended":
                value = ContractStatus.Suspended;
                return true;
            case "completed":
                value = ContractStatus.Completed;
                return true;
            case "terminated":
                value = ContractStatus.Terminated;
                return true;
            case "closed":
                value = ContractStatus.Closed;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static bool IsPricedLeaf(this BoqItemKind value) =>
        value is BoqItemKind.Item or BoqItemKind.Provisional or BoqItemKind.Daywork;

    public static string ToDbString(this BoqItemKind value) => value switch
    {
        BoqItemKind.Group => "group",
        BoqItemKind.Item => "item",
        BoqItemKind.Provisional => "provisional",
        BoqItemKind.Daywork => "daywork",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseBoqItemKind(string? raw, out BoqItemKind value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "group":
                value = BoqItemKind.Group;
                return true;
            case "item":
                value = BoqItemKind.Item;
                return true;
            case "provisional":
                value = BoqItemKind.Provisional;
                return true;
            case "daywork":
                value = BoqItemKind.Daywork;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static ContractType ParseContractTypeOrDefault(string? raw) =>
        TryParseContractType(raw, out var parsed) ? parsed : ContractType.Measure;

    public static ContractStatus ParseContractStatusOrDefault(string? raw) =>
        TryParseContractStatus(raw, out var parsed) ? parsed : ContractStatus.Draft;

    public static BoqItemKind ParseBoqItemKind(string? raw) =>
        TryParseBoqItemKind(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported BOQ item kind '{raw}'.");

    public static string ToDbString(this MeasurementStatus value) => value switch
    {
        MeasurementStatus.Draft => "draft",
        MeasurementStatus.Verified => "verified",
        MeasurementStatus.Locked => "locked",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static MeasurementStatus ParseMeasurementStatus(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "draft" => MeasurementStatus.Draft,
        "verified" => MeasurementStatus.Verified,
        "locked" => MeasurementStatus.Locked,
        _ => throw new InvalidOperationException($"Unsupported measurement status '{raw}'.")
    };

    public static string ToDbString(this ApplicationStatus value) => value switch
    {
        ApplicationStatus.Draft => "draft",
        ApplicationStatus.PendingReview => "pending_review",
        ApplicationStatus.Reviewed => "reviewed",
        ApplicationStatus.Submitted => "submitted",
        ApplicationStatus.Returned => "returned",
        ApplicationStatus.Certified => "certified",
        ApplicationStatus.Invoiced => "invoiced",
        ApplicationStatus.PartiallyCollected => "partially_collected",
        ApplicationStatus.Collected => "collected",
        ApplicationStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseApplicationStatus(string? raw, out ApplicationStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "draft": value = ApplicationStatus.Draft; return true;
            case "pending_review": value = ApplicationStatus.PendingReview; return true;
            case "reviewed": value = ApplicationStatus.Reviewed; return true;
            case "submitted": value = ApplicationStatus.Submitted; return true;
            case "returned": value = ApplicationStatus.Returned; return true;
            case "certified": value = ApplicationStatus.Certified; return true;
            case "invoiced": value = ApplicationStatus.Invoiced; return true;
            case "partially_collected": value = ApplicationStatus.PartiallyCollected; return true;
            case "collected": value = ApplicationStatus.Collected; return true;
            case "cancelled": value = ApplicationStatus.Cancelled; return true;
            default: value = default; return false;
        }
    }

    public static ApplicationStatus ParseApplicationStatus(string? raw) =>
        TryParseApplicationStatus(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported application status '{raw}'.");

    public static string ToDbString(this DeductionType value) => value switch
    {
        DeductionType.Penalty => "penalty",
        DeductionType.ClientSuppliedMaterial => "client_supplied_material",
        DeductionType.Insurance => "insurance",
        DeductionType.StampDuty => "stamp_duty",
        DeductionType.Withholding => "withholding",
        DeductionType.BackChargeClient => "back_charge_client",
        DeductionType.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseDeductionType(string? raw, out DeductionType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "penalty": value = DeductionType.Penalty; return true;
            case "client_supplied_material": value = DeductionType.ClientSuppliedMaterial; return true;
            case "insurance": value = DeductionType.Insurance; return true;
            case "stamp_duty": value = DeductionType.StampDuty; return true;
            case "withholding": value = DeductionType.Withholding; return true;
            case "back_charge_client": value = DeductionType.BackChargeClient; return true;
            case "other": value = DeductionType.Other; return true;
            default: value = default; return false;
        }
    }

    public static DeductionType ParseDeductionType(string? raw) =>
        TryParseDeductionType(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported deduction type '{raw}'.");

    public static string ToDbString(this DifferenceScope value) => value switch
    {
        DifferenceScope.Line => "line",
        DifferenceScope.Variation => "variation",
        DifferenceScope.Advance => "advance",
        DifferenceScope.Retention => "retention",
        DifferenceScope.Deduction => "deduction",
        DifferenceScope.Vat => "vat",
        DifferenceScope.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseDifferenceScope(string? raw, out DifferenceScope value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "line": value = DifferenceScope.Line; return true;
            case "variation": value = DifferenceScope.Variation; return true;
            case "advance": value = DifferenceScope.Advance; return true;
            case "retention": value = DifferenceScope.Retention; return true;
            case "deduction": value = DifferenceScope.Deduction; return true;
            case "vat": value = DifferenceScope.Vat; return true;
            case "other": value = DifferenceScope.Other; return true;
            default: value = default; return false;
        }
    }

    public static DifferenceScope ParseDifferenceScope(string? raw) =>
        TryParseDifferenceScope(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported difference scope '{raw}'.");

    public static string ToDbString(this DifferenceReason value) => value switch
    {
        DifferenceReason.QuantityNotAccepted => "quantity_not_accepted",
        DifferenceReason.RateDispute => "rate_dispute",
        DifferenceReason.WorkNotInspected => "work_not_inspected",
        DifferenceReason.MissingDocuments => "missing_documents",
        DifferenceReason.VariationNotAccepted => "variation_not_accepted",
        DifferenceReason.ArithmeticCorrection => "arithmetic_correction",
        DifferenceReason.DeductionAdded => "deduction_added",
        DifferenceReason.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseDifferenceReason(string? raw, out DifferenceReason value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "quantity_not_accepted": value = DifferenceReason.QuantityNotAccepted; return true;
            case "rate_dispute": value = DifferenceReason.RateDispute; return true;
            case "work_not_inspected": value = DifferenceReason.WorkNotInspected; return true;
            case "missing_documents": value = DifferenceReason.MissingDocuments; return true;
            case "variation_not_accepted": value = DifferenceReason.VariationNotAccepted; return true;
            case "arithmetic_correction": value = DifferenceReason.ArithmeticCorrection; return true;
            case "deduction_added": value = DifferenceReason.DeductionAdded; return true;
            case "other": value = DifferenceReason.Other; return true;
            default: value = default; return false;
        }
    }

    public static DifferenceReason ParseDifferenceReason(string? raw) =>
        TryParseDifferenceReason(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported difference reason '{raw}'.");

    public static string ToDbString(this DisputeStatus value) => value switch
    {
        DisputeStatus.Accepted => "accepted",
        DisputeStatus.Disputed => "disputed",
        DisputeStatus.Resolved => "resolved",
        DisputeStatus.WrittenOff => "written_off",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseDisputeStatus(string? raw, out DisputeStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "accepted": value = DisputeStatus.Accepted; return true;
            case "disputed": value = DisputeStatus.Disputed; return true;
            case "resolved": value = DisputeStatus.Resolved; return true;
            case "written_off": value = DisputeStatus.WrittenOff; return true;
            default: value = default; return false;
        }
    }

    public static DisputeStatus ParseDisputeStatus(string? raw) =>
        TryParseDisputeStatus(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported dispute status '{raw}'.");

    public static string ToDbString(this RetentionReleaseStage value) => value switch
    {
        RetentionReleaseStage.PreliminaryHandover => "preliminary_handover",
        RetentionReleaseStage.FinalHandover => "final_handover",
        RetentionReleaseStage.AfterDlp => "after_dlp",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseRetentionReleaseStage(string? raw, out RetentionReleaseStage value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "preliminary_handover": value = RetentionReleaseStage.PreliminaryHandover; return true;
            case "final_handover": value = RetentionReleaseStage.FinalHandover; return true;
            case "after_dlp": value = RetentionReleaseStage.AfterDlp; return true;
            default: value = default; return false;
        }
    }

    public static RetentionReleaseStage ParseRetentionReleaseStage(string? raw) =>
        TryParseRetentionReleaseStage(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported retention release stage '{raw}'.");

    public static string ToDbString(this RetentionLedgerEntryType value) => value switch
    {
        RetentionLedgerEntryType.Held => "held",
        RetentionLedgerEntryType.Released => "released",
        RetentionLedgerEntryType.Reversal => "reversal",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseRetentionLedgerEntryType(string? raw, out RetentionLedgerEntryType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "held": value = RetentionLedgerEntryType.Held; return true;
            case "released": value = RetentionLedgerEntryType.Released; return true;
            case "reversal": value = RetentionLedgerEntryType.Reversal; return true;
            default: value = default; return false;
        }
    }

    public static RetentionLedgerEntryType ParseRetentionLedgerEntryType(string? raw) =>
        TryParseRetentionLedgerEntryType(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported retention ledger entry type '{raw}'.");

    public static string ToDbString(this RetentionReleaseStatus value) => value switch
    {
        RetentionReleaseStatus.Requested => "requested",
        RetentionReleaseStatus.Approved => "approved",
        RetentionReleaseStatus.Invoiced => "invoiced",
        RetentionReleaseStatus.Collected => "collected",
        RetentionReleaseStatus.Rejected => "rejected",
        RetentionReleaseStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseRetentionReleaseStatus(string? raw, out RetentionReleaseStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "requested": value = RetentionReleaseStatus.Requested; return true;
            case "approved": value = RetentionReleaseStatus.Approved; return true;
            case "invoiced": value = RetentionReleaseStatus.Invoiced; return true;
            case "collected": value = RetentionReleaseStatus.Collected; return true;
            case "rejected": value = RetentionReleaseStatus.Rejected; return true;
            case "cancelled": value = RetentionReleaseStatus.Cancelled; return true;
            default: value = default; return false;
        }
    }

    public static RetentionReleaseStatus ParseRetentionReleaseStatus(string? raw) =>
        TryParseRetentionReleaseStatus(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported retention release status '{raw}'.");

    public static string ToDbString(this CloseoutHandoverType value) => value switch
    {
        CloseoutHandoverType.Preliminary => "preliminary",
        CloseoutHandoverType.Final => "final",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseCloseoutHandoverType(string? raw, out CloseoutHandoverType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "preliminary": value = CloseoutHandoverType.Preliminary; return true;
            case "final": value = CloseoutHandoverType.Final; return true;
            default: value = default; return false;
        }
    }

    public static CloseoutHandoverType ParseCloseoutHandoverType(string? raw) =>
        TryParseCloseoutHandoverType(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported closeout handover type '{raw}'.");

    public static string ToDbString(this GuaranteeType value) => value switch
    {
        GuaranteeType.Performance => "performance",
        GuaranteeType.AdvancePayment => "advance_payment",
        GuaranteeType.RetentionBond => "retention_bond",
        GuaranteeType.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseGuaranteeType(string? raw, out GuaranteeType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "performance": value = GuaranteeType.Performance; return true;
            case "advance_payment": value = GuaranteeType.AdvancePayment; return true;
            case "retention_bond": value = GuaranteeType.RetentionBond; return true;
            case "other": value = GuaranteeType.Other; return true;
            default: value = default; return false;
        }
    }

    public static GuaranteeType ParseGuaranteeType(string? raw) =>
        TryParseGuaranteeType(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported guarantee type '{raw}'.");

    public static string ToDbString(this GuaranteeStatus value) => value switch
    {
        GuaranteeStatus.Active => "active",
        GuaranteeStatus.Expiring => "expiring",
        GuaranteeStatus.Renewed => "renewed",
        GuaranteeStatus.Expired => "expired",
        GuaranteeStatus.Released => "released",
        GuaranteeStatus.Called => "called",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseGuaranteeStatus(string? raw, out GuaranteeStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "active": value = GuaranteeStatus.Active; return true;
            case "expiring": value = GuaranteeStatus.Expiring; return true;
            case "renewed": value = GuaranteeStatus.Renewed; return true;
            case "expired": value = GuaranteeStatus.Expired; return true;
            case "released": value = GuaranteeStatus.Released; return true;
            case "called": value = GuaranteeStatus.Called; return true;
            default: value = default; return false;
        }
    }

    public static GuaranteeStatus ParseGuaranteeStatus(string? raw) =>
        TryParseGuaranteeStatus(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported guarantee status '{raw}'.");
}
