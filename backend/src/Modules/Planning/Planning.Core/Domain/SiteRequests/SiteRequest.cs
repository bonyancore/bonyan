using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using System.Text.Json;

namespace Construction.Planning.Core.Domain.SiteRequests;

public sealed class SiteRequest : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<SiteRequestLine> _lines = [];
    private SiteRequest() { }

    public Guid Id { get; private set; }
    public string RequestNo { get; private set; } = default!;
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid? ActivityId { get; private set; }
    public Guid? ZoneId { get; private set; }
    public Guid ClientRequestId { get; private set; }
    public Guid RequestedBy { get; private set; }
    public Guid? ConfirmedBy { get; private set; }
    public DateOnly NeededByDate { get; private set; }
    public string RequestType { get; private set; } = default!;
    public string Currency { get; private set; } = default!;
    public string Priority { get; private set; } = default!;
    public string Status { get; private set; } = default!;
    public string? DecisionNote { get; private set; }
    public string? Notes { get; private set; }
    public IReadOnlyCollection<SiteRequestLine> Lines => _lines.AsReadOnly();
    public string ChangesJson { get; private set; } = "[]";
    public IReadOnlyCollection<SiteRequestLineChange> Changes =>
        JsonSerializer.Deserialize<SiteRequestLineChange[]>(ChangesJson) ?? [];
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static SiteRequest Create(Guid id, TenantId tenantId, Guid projectId, Guid workPackageId,
        Guid? activityId, Guid? zoneId, Guid clientRequestId, Guid requestedBy, DateOnly neededByDate,
        DateOnly today, string requestType, string priority, string currency, string requestNo,
        IEnumerable<SiteRequestLine> lines, string? notes = null)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || workPackageId == Guid.Empty ||
            clientRequestId == Guid.Empty || requestedBy == Guid.Empty || activityId == Guid.Empty || zoneId == Guid.Empty)
            throw new DomainRuleViolation("planning.site_request_invalid");
        if (neededByDate == default || neededByDate < today)
            throw new DomainRuleViolation("planning.needed_by_in_past");
        if (requestType is not ("material" or "equipment" or "labour") || priority is not ("normal" or "urgent"))
            throw new DomainRuleViolation("planning.site_request_invalid");
        if (currency is null || currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw new DomainRuleViolation("planning.site_request_currency_invalid");
        if (string.IsNullOrWhiteSpace(requestNo)) throw new DomainRuleViolation("planning.site_request_invalid");
        if ((notes?.Trim().Length ?? 0) > 4000) throw new DomainRuleViolation("planning.site_request_invalid");
        var items = lines?.ToList() ?? [];
        if (items.Count == 0) throw new DomainRuleViolation("planning.site_request_no_lines");
        if (items.Select(x => x.Id).Distinct().Count() != items.Count || items.Any(x => x.NeededByDate < neededByDate))
            throw new DomainRuleViolation("planning.site_request_line_invalid");
        var request = new SiteRequest
        {
            Id = id, TenantId = tenantId, ProjectId = projectId, WorkPackageId = workPackageId,
            ActivityId = activityId, ZoneId = zoneId, ClientRequestId = clientRequestId,
            RequestedBy = requestedBy, NeededByDate = neededByDate, RequestType = requestType,
            Priority = priority, Currency = currency, RequestNo = requestNo.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), Status = "draft"
        };
        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            item.Attach(tenantId, projectId, id, index + 1);
            request._lines.Add(item);
        }
        return request;
    }

    public void Submit(Guid actorId)
    {
        if (actorId != RequestedBy || Status is not ("draft" or "returned"))
            throw new DomainRuleViolation("planning.site_request_wrong_state");
        Status = "submitted";
    }

    public void Confirm(Guid actorId, IReadOnlyCollection<SiteRequestLineDecision>? adjustments = null)
    {
        if (Status != "submitted") throw new DomainRuleViolation("planning.site_request_wrong_state");
        if (actorId == Guid.Empty || actorId == RequestedBy)
            throw new DomainRuleViolation("planning.site_request_self_confirm");
        var changes = adjustments ?? [];
        if (changes.Select(x => x.LineId).Distinct().Count() != changes.Count ||
            changes.Any(x => (x.Quantity != 0 && !SiteRequestLine.ValidStoredAmount(x.Quantity)) || x.NeededByDate < NeededByDate ||
                _lines.All(line => line.Id != x.LineId)))
            throw new DomainRuleViolation("planning.site_request_line_invalid");
        var newQuantities = _lines.Select(line => changes.FirstOrDefault(x => x.LineId == line.Id)?.Quantity ?? line.Quantity);
        if (newQuantities.All(quantity => quantity == 0))
            throw new DomainRuleViolation("planning.site_request_all_lines_rejected");
        var recordedChanges = Changes.ToList();
        foreach (var adjustment in changes)
        {
            var line = _lines.Single(x => x.Id == adjustment.LineId);
            if (line.Quantity != adjustment.Quantity || line.NeededByDate != adjustment.NeededByDate)
            {
                recordedChanges.Add(new SiteRequestLineChange(line.Id, line.Quantity, adjustment.Quantity,
                    line.NeededByDate, adjustment.NeededByDate, actorId));
                line.Adjust(adjustment.Quantity, adjustment.NeededByDate);
            }
        }
        ChangesJson = JsonSerializer.Serialize(recordedChanges);
        ConfirmedBy = actorId;
        Status = "confirmed";
    }

    public void Decide(Guid actorId, bool returned, string note)
    {
        if (Status != "submitted") throw new DomainRuleViolation("planning.site_request_wrong_state");
        if (actorId == Guid.Empty || actorId == RequestedBy)
            throw new DomainRuleViolation("planning.site_request_self_confirm");
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 4000) throw new DomainRuleViolation("planning.reason_required");
        DecisionNote = note.Trim();
        Status = returned ? "returned" : "rejected";
    }

    public void Cancel(Guid actorId, string reason)
    {
        if (actorId != RequestedBy || Status is not ("draft" or "submitted" or "returned" or "confirmed"))
            throw new DomainRuleViolation("planning.site_request_wrong_state");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 4000) throw new DomainRuleViolation("planning.reason_required");
        DecisionNote = reason.Trim();
        Status = "cancelled";
    }

    public void Complete(Guid actorId)
    {
        if (Status != "confirmed")
            throw new DomainRuleViolation("planning.site_request_wrong_state");
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("planning.site_request_wrong_state");
        Status = "completed";
    }
}

public sealed class SiteRequestLine : ITenantScopedEntity
{
    private SiteRequestLine() { }
    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid SiteRequestId { get; private set; }
    public int LineNo { get; private set; }
    public Guid? MaterialId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public string? ItemDescription { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal EstimatedUnitPrice { get; private set; }
    public string UnitCode { get; private set; } = default!;
    public DateOnly NeededByDate { get; private set; }

    public static SiteRequestLine Create(Guid id, Guid costCodeId, Guid? materialId, string? description,
        decimal quantity, string unitCode, DateOnly neededByDate, decimal estimatedUnitPrice)
    {
        if (id == Guid.Empty || costCodeId == Guid.Empty || materialId == Guid.Empty || !ValidStoredAmount(quantity) ||
            !ValidStoredAmount(estimatedUnitPrice) ||
            string.IsNullOrWhiteSpace(unitCode) || unitCode.Trim().Length > 32 || (description?.Trim().Length ?? 0) > 500 || neededByDate == default ||
            (materialId is null && (description?.Trim().Length ?? 0) < 3))
            throw new DomainRuleViolation("planning.site_request_line_invalid");
        return new SiteRequestLine { Id = id, CostCodeId = costCodeId, MaterialId = materialId, ItemDescription = description?.Trim(),
            Quantity = quantity, UnitCode = unitCode.Trim(), NeededByDate = neededByDate,
            EstimatedUnitPrice = estimatedUnitPrice };
    }

    internal void Adjust(decimal quantity, DateOnly neededByDate)
    {
        Quantity = quantity;
        NeededByDate = neededByDate;
    }

    internal void Attach(TenantId tenantId, Guid projectId, Guid requestId, int lineNo)
    {
        if (SiteRequestId != Guid.Empty && SiteRequestId != requestId)
            throw new DomainRuleViolation("planning.site_request_line_invalid");
        TenantId = tenantId;
        ProjectId = projectId;
        SiteRequestId = requestId;
        LineNo = lineNo;
    }

    internal static bool ValidStoredAmount(decimal amount) =>
        amount is > 0m and <= 99_999_999_999_999.9999m && decimal.Round(amount, 4) == amount;
}

public sealed record SiteRequestLineDecision(Guid LineId, decimal Quantity, DateOnly NeededByDate);
public sealed record SiteRequestLineChange(Guid LineId, decimal OldQuantity, decimal NewQuantity,
    DateOnly OldNeededByDate, DateOnly NewNeededByDate, Guid ChangedBy);
