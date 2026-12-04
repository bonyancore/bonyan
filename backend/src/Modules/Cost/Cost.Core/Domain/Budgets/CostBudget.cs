using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Budgets;

/// <summary>
/// A versioned project budget (spec 08 §4.3, BR-CST-01…05). Exactly one draft and one current
/// approved version per project; an approved version is frozen, and a change is a new version
/// with <see cref="SupersedesId"/> and a mandatory <see cref="ChangeReason"/> (BR-X-03).
/// </summary>
public sealed class CostBudget : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public const int MaxLines = 5000;

    private readonly List<CostBudgetLine> _lines = [];
    private readonly List<IBudgetDomainEvent> _domainEvents = [];

    private CostBudget() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string? Number { get; private set; }
    public int Version { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public string? ChangeReason { get; private set; }
    public BudgetStatus Status { get; private set; }
    public bool IsCurrent { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Currency { get; private set; } = default!;
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? RejectionReason { get; private set; }

    public IReadOnlyList<CostBudgetLine> Lines => _lines;
    public IReadOnlyList<IBudgetDomainEvent> DomainEvents => _domainEvents;

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    /// <summary>
    /// Creates a draft. Version 1 starts a chain; version ≥ 2 must say why the approved
    /// version is being superseded (BR-X-03) and must point at the version it replaces.
    /// </summary>
    public static CostBudget CreateDraft(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        string currency,
        int version = 1,
        Guid? supersedesId = null,
        string? changeReason = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Budget id cannot be empty.", nameof(id));

        if (projectId == Guid.Empty)
            throw new DomainRuleViolation("cost.line_invalid");

        if (version < 1)
            throw new ArgumentOutOfRangeException(nameof(version), version, "Version starts at 1.");

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new DomainRuleViolation("cost.currency_not_supported");

        tenantId.EnsureValid();

        var reason = Normalize(changeReason);

        if (version == 1 && supersedesId is not null)
            throw new DomainRuleViolation("cost.invalid_state_transition");

        if (version > 1 && (reason is null || supersedesId is null))
            throw new DomainRuleViolation("cost.reason_required");

        return new CostBudget
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            Currency = currency.Trim().ToUpperInvariant(),
            Version = version,
            SupersedesId = supersedesId,
            ChangeReason = reason,
            Status = BudgetStatus.Draft,
            IsCurrent = false,
            TotalAmount = 0m
        };
    }

    /// <summary>
    /// Replaces every line of a draft atomically (the bulk save). The total is recomputed from
    /// the lines, so it can never disagree with them.
    /// </summary>
    public void ReplaceLines(IEnumerable<CostBudgetLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        EnsureEditable();

        var replacement = lines.ToList();

        if (replacement.Count > MaxLines)
            throw new DomainRuleViolation("cost.budget_too_many_lines");

        foreach (var line in replacement)
        {
            if (line.BudgetId != Id)
                throw new DomainRuleViolation("cost.line_invalid");

            if (line.TenantId.Value != TenantId.Value)
                throw new DomainRuleViolation("cost.line_invalid");
        }

        if (replacement
            .GroupBy(line => (line.WorkPackageId, line.CostCodeId))
            .Any(group => group.Count() > 1))
        {
            throw new DomainRuleViolation("cost.line_duplicate");
        }

        _lines.Clear();
        _lines.AddRange(replacement);
        RecalculateTotal();
    }

    /// <summary>Submits the draft for approval; submission is all-or-nothing.</summary>
    public void Submit(bool allowUnverifiedReferences = false)
    {
        EnsureStatus(BudgetStatus.Draft, BudgetStatus.Submitted);

        if (_lines.Count == 0 || _lines.Any(line => !line.HasAmount))
            throw new DomainRuleViolation("cost.budget_incomplete");

        if (!allowUnverifiedReferences
            && _lines.Any(line => line.ReferenceStatus == BudgetReferenceStatus.Unverified))
        {
            throw new DomainRuleViolation("cost.reference_catalog_unavailable");
        }

        Status = BudgetStatus.Submitted;
    }

    /// <summary>Records the number allocated by the <c>BUD</c> series, inside the submit transaction.</summary>
    public void AttachNumber(string number)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new ArgumentException("Number is required.", nameof(number));

        if (Status != BudgetStatus.Submitted)
            throw new DomainRuleViolation("cost.invalid_state_transition");

        Number = number.Trim();
    }

    /// <summary>
    /// Records the approval instance created in the same transaction as the submission (D-201-6),
    /// so the reference can never point at an instance that was rolled back.
    /// </summary>
    public void AttachApprovalInstance(Guid approvalInstanceId)
    {
        if (approvalInstanceId == Guid.Empty)
            throw new ArgumentException("Approval instance id cannot be empty.", nameof(approvalInstanceId));

        if (Status != BudgetStatus.Submitted)
            throw new DomainRuleViolation("cost.invalid_state_transition");

        ApprovalInstanceId = approvalInstanceId;
    }

    public void MarkSubmittedBy(Guid actorId, DateTimeOffset at)
    {
        if (Status != BudgetStatus.Submitted)
            throw new DomainRuleViolation("cost.invalid_state_transition");

        SubmittedBy = actorId;
        SubmittedAt = at;
    }

    /// <summary>Applies an approval outcome. Raises the event once; a repeated call is a state error.</summary>
    public void MarkApproved(Guid? approvalInstanceId, DateTimeOffset at)
    {
        EnsureStatus(BudgetStatus.Submitted, BudgetStatus.Approved);

        Status = BudgetStatus.Approved;
        IsCurrent = true;
        ApprovedAt = at;

        if (approvalInstanceId is { } instance)
            ApprovalInstanceId = instance;

        var lines = _lines.Select(line => line.ToSnapshot()).ToList();

        _domainEvents.Add(Version == 1
            ? new BudgetApproved(Id, TenantId.Value, ProjectId, Version, TotalAmount, Currency, lines)
        _domainEvents.Add(Version == 1
            ? new BudgetApproved(Id, TenantId.Value, ProjectId, Version, TotalAmount, Currency)
            : new BudgetRevised(
                Id,
                TenantId.Value,
                ProjectId,
                Version,
                Version - 1,
                ChangeReason ?? string.Empty,
                TotalAmount,
                Currency,
                lines));
                Currency));
    }

    public void MarkRejected(string? reason, DateTimeOffset at)
    {
        EnsureStatus(BudgetStatus.Submitted, BudgetStatus.Rejected);

        Status = BudgetStatus.Rejected;
        RejectionReason = Normalize(reason);
        IsCurrent = false;
        ApprovedAt = null;
        UpdatedAt = at.UtcDateTime;
    }

    /// <summary>Cancels a draft or a submitted budget; a decided budget is terminal.</summary>
    public void Cancel()
    {
        if (Status is not (BudgetStatus.Draft or BudgetStatus.Submitted))
            throw new DomainRuleViolation("cost.invalid_state_transition");

        Status = BudgetStatus.Cancelled;
        IsCurrent = false;
    }

    /// <summary>Called on the previous approved version when a newer version becomes current.</summary>
    public void MarkSuperseded()
    {
        EnsureStatus(BudgetStatus.Approved, BudgetStatus.Superseded);

        Status = BudgetStatus.Superseded;
        IsCurrent = false;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    private void EnsureEditable()
    {
        if (Status != BudgetStatus.Draft)
            throw new DomainRuleViolation("cost.budget_not_editable");
    }

    private void EnsureStatus(BudgetStatus expected, BudgetStatus target)
    {
        if (Status != expected)
            throw new DomainRuleViolation("cost.invalid_state_transition");

        _ = target;
    }

    private void RecalculateTotal()
    {
        var total = 0m;

        foreach (var line in _lines)
            total += line.TotalAmount;

        TotalAmount = BudgetMath.Round4(total);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
