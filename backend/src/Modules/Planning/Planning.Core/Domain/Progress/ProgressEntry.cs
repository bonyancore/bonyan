using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using System.Text.Json;

namespace Construction.Planning.Core.Domain.Progress;

/// <summary>A submitted measurement. Verified quantities are kept separately from reported quantities.</summary>
public sealed class ProgressEntry : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ProgressEntry() { }

    public Guid Id { get; private set; }
    public string EntryNo { get; private set; } = default!;
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid ActivityId { get; private set; }
    public Guid? ZoneId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public string Method { get; private set; } = default!;
    public decimal? QuantityDone { get; private set; }
    public decimal? CumulativeQuantity { get; private set; }
    public string? UnitCode { get; private set; }
    public decimal ReportedPct { get; private set; }
    public decimal? VerifiedQty { get; private set; }
    public decimal? VerifiedPct { get; private set; }
    public string Status { get; private set; } = default!;
    public Guid EnteredBy { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public string? Reason { get; private set; }
    public Guid? SupersedesProgressRecordId { get; private set; }
    public int Version { get; private set; }
    public string StageLinesJson { get; private set; } = "[]";
    public IReadOnlyCollection<StageProgress> StageLines =>
        JsonSerializer.Deserialize<StageProgress[]>(StageLinesJson) ?? [];
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ProgressEntry CreateQuantity(
        Guid id, TenantId tenantId, Guid projectId, Guid workPackageId, Guid activityId, Guid? zoneId,
        DateOnly entryDate, DateOnly today, Guid actorId, decimal quantityDone, string unitCode,
        string activityUnitCode, decimal plannedQuantity, decimal previousCumulativeQuantity,
        string entryNo, bool allowOver100 = false, Guid? supersedesProgressRecordId = null,
        string? reason = null)
    {
        ValidateIdentity(id, tenantId, projectId, workPackageId, activityId, actorId, entryDate, today);
        if (quantityDone <= 0 || quantityDone > 99_999_999_999_999.9999m || decimal.Round(quantityDone, 4) != quantityDone ||
            plannedQuantity <= 0 || previousCumulativeQuantity < 0)
            throw new DomainRuleViolation("planning.progress_quantity_invalid");
        if (string.IsNullOrWhiteSpace(unitCode) || !string.Equals(unitCode, activityUnitCode, StringComparison.Ordinal))
            throw new DomainRuleViolation("planning.progress_unit_mismatch");
        var cumulative = previousCumulativeQuantity + quantityDone;
        if (cumulative > 99_999_999_999_999.9999m)
            throw new DomainRuleViolation("planning.progress_quantity_invalid");
        if (!allowOver100 && cumulative > plannedQuantity)
            throw new DomainRuleViolation("planning.progress_over_100");
        var entry = New(id, tenantId, projectId, workPackageId, activityId, zoneId, entryDate, actorId,
            "quantity", quantityDone, unitCode, Percentage(cumulative, plannedQuantity), entryNo,
            supersedesProgressRecordId, reason);
        entry.CumulativeQuantity = cumulative;
        return entry;
    }

    public static ProgressEntry CreateMilestone(
        Guid id, TenantId tenantId, Guid projectId, Guid workPackageId, Guid activityId, Guid? zoneId,
        DateOnly entryDate, DateOnly today, Guid actorId, bool completed, string entryNo,
        Guid? supersedesProgressRecordId = null, string? reason = null)
    {
        ValidateIdentity(id, tenantId, projectId, workPackageId, activityId, actorId, entryDate, today);
        return New(id, tenantId, projectId, workPackageId, activityId, zoneId, entryDate, actorId,
            "milestone", null, null, completed ? 100m : 0m, entryNo, supersedesProgressRecordId, reason);
    }

    public static ProgressEntry CreateStage(
        Guid id, TenantId tenantId, Guid projectId, Guid workPackageId, Guid activityId, Guid? zoneId,
        DateOnly entryDate, DateOnly today, Guid actorId, IReadOnlyCollection<StageProgress> stages,
        string entryNo, Guid? supersedesProgressRecordId = null, string? reason = null)
    {
        ValidateIdentity(id, tenantId, projectId, workPackageId, activityId, actorId, entryDate, today);
        if (stages is null || stages.Count == 0 || stages.Any(s => s.StageId == Guid.Empty ||
            s.WeightPct <= 0 || s.PctDone < 0 || s.PctDone > 100 ||
            decimal.Round(s.WeightPct, 4) != s.WeightPct || decimal.Round(s.PctDone, 4) != s.PctDone) ||
            stages.Select(s => s.StageId).Distinct().Count() != stages.Count ||
            stages.Sum(s => s.WeightPct) != 100m)
            throw new DomainRuleViolation("planning.stage_weights_invalid");
        var percentage = decimal.Round(stages.Sum(s => s.WeightPct * s.PctDone / 100m),
            4, MidpointRounding.AwayFromZero);
        var entry = New(id, tenantId, projectId, workPackageId, activityId, zoneId, entryDate, actorId,
            "stage", null, null, percentage, entryNo, supersedesProgressRecordId, reason);
        entry.StageLinesJson = JsonSerializer.Serialize(stages);
        return entry;
    }

    /// <summary>Marks this entry as replaced by a correction. The replacement keeps the audit link.</summary>
    public void Supersede(Guid replacementId)
    {
        if (replacementId == Guid.Empty)
            throw new DomainRuleViolation("planning.progress_entry_invalid");
        if (Status == "superseded")
            throw new DomainRuleViolation("planning.progress_entry_superseded");
        Status = "superseded";
    }

    public void Verify(Guid actorId, decimal? verifiedQuantity, decimal? verifiedPercentage)
    {
        if (Status != "entered") throw new DomainRuleViolation("planning.entry_not_verifiable");
        if (actorId == Guid.Empty || actorId == EnteredBy)
            throw new DomainRuleViolation("planning.self_verify_not_allowed");
        if (Method == "quantity" && (verifiedQuantity is null || verifiedQuantity < 0 ||
            verifiedQuantity > 99_999_999_999_999.9999m || decimal.Round(verifiedQuantity.Value, 4) != verifiedQuantity))
            throw new DomainRuleViolation("planning.progress_quantity_invalid");
        if (verifiedPercentage is null || verifiedPercentage < 0 || verifiedPercentage > 100)
            throw new DomainRuleViolation("planning.progress_percentage_invalid");
        if (Method == "milestone" && verifiedPercentage is not (0m or 100m))
            throw new DomainRuleViolation("planning.progress_percentage_invalid");
        VerifiedQty = verifiedQuantity;
        VerifiedPct = verifiedPercentage;
        VerifiedBy = actorId;
        Status = "verified";
        Version++;
    }

    public void Reject(Guid actorId, string reason)
    {
        if (Status != "entered") throw new DomainRuleViolation("planning.entry_not_verifiable");
        if (actorId == Guid.Empty || actorId == EnteredBy)
            throw new DomainRuleViolation("planning.self_verify_not_allowed");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainRuleViolation("planning.reason_required");
        Reason = reason.Trim();
        Status = "rejected";
    }

    private static decimal Percentage(decimal quantity, decimal planned) =>
        decimal.Round(Math.Min(100m, quantity / planned * 100m), 4, MidpointRounding.AwayFromZero);

    private static void ValidateIdentity(Guid id, TenantId tenantId, Guid projectId, Guid workPackageId,
        Guid activityId, Guid actorId, DateOnly entryDate, DateOnly today)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || workPackageId == Guid.Empty ||
            activityId == Guid.Empty || actorId == Guid.Empty || entryDate == default || entryDate > today)
            throw new DomainRuleViolation("planning.progress_entry_invalid");
    }

    private static ProgressEntry New(Guid id, TenantId tenantId, Guid projectId, Guid workPackageId,
        Guid activityId, Guid? zoneId, DateOnly entryDate, Guid actorId, string method,
        decimal? quantity, string? unit, decimal percentage, string entryNo,
        Guid? supersedesProgressRecordId = null, string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(entryNo)) throw new DomainRuleViolation("planning.progress_entry_invalid");
        if (supersedesProgressRecordId == Guid.Empty) throw new DomainRuleViolation("planning.progress_entry_invalid");
        if (supersedesProgressRecordId is not null && string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("planning.reason_required");
        if (supersedesProgressRecordId == id) throw new DomainRuleViolation("planning.progress_entry_invalid");
        return new ProgressEntry
        {
            Id = id, EntryNo = entryNo.Trim(), TenantId = tenantId, ProjectId = projectId, WorkPackageId = workPackageId,
            ActivityId = activityId, ZoneId = zoneId, EntryDate = entryDate, EnteredBy = actorId,
            Method = method, QuantityDone = quantity, UnitCode = unit, ReportedPct = percentage,
            Status = "entered", Version = 1,
            SupersedesProgressRecordId = supersedesProgressRecordId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        };
    }
}

public sealed record StageProgress(Guid StageId, decimal WeightPct, decimal PctDone);
