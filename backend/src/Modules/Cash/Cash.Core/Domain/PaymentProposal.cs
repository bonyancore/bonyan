using System.Text.Json;
using Construction.Cash.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Cash payment proposal for Cash Flow R1 (Phase 6.2).
/// Groups eligible unpaid payables into a proposed payment run before approval/acceptance.
/// Enforces segregation of duties between creator and acceptor.
/// </summary>
public sealed class PaymentProposal
{
    public const string StatusDraft = "draft";
    public const string StatusAccepted = "accepted";
    public const string StatusRejected = "rejected";
    public const string StatusCancelled = "cancelled";

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string Currency { get; private set; } = "EGP";
    public DateOnly ProposedDate { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Status { get; private set; } = StatusDraft;
    public string ItemsJson { get; private set; } = "[]";
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionReason { get; private set; }

    private PaymentProposal() { }

    public static PaymentProposal Create(
        Guid tenantId,
        Guid projectId,
        string label,
        string currency,
        DateOnly proposedDate,
        IReadOnlyList<PaymentProposalItemDto> items,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (projectId == Guid.Empty) throw new ArgumentException("ProjectId is required.", nameof(projectId));
        if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label is required.", nameof(label));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));
        if (items is null || items.Count == 0)
            throw new ArgumentException("At least one payable item is required.", nameof(items));
        if (items.Any(i => i.PayableId == Guid.Empty || i.ProposedAmount <= 0m))
            throw new ArgumentException("Each proposal item must reference a payable and have a positive amount.", nameof(items));

        var total = decimal.Round(items.Sum(i => i.ProposedAmount), 4, MidpointRounding.AwayFromZero);
        var now = clock.UtcNow;
        return new PaymentProposal
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            Label = label.Trim(),
            Currency = currency.Trim().ToUpperInvariant(),
            ProposedDate = proposedDate,
            TotalAmount = total,
            Status = StatusDraft,
            ItemsJson = JsonSerializer.Serialize(items),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public IReadOnlyList<PaymentProposalItemDto> GetItems() =>
        JsonSerializer.Deserialize<List<PaymentProposalItemDto>>(ItemsJson) ?? [];

    public void Accept(string? reason, Guid actorId, IClock clock)
    {
        if (Status != StatusDraft)
            throw new InvalidOperationException("Only draft payment proposals can be accepted.");
        if (CreatedBy == actorId)
            throw new InvalidOperationException("The creator cannot accept their own payment proposal.");

        Status = StatusAccepted;
        DecidedBy = actorId;
        DecidedAt = clock.UtcNow;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Reject(string reason, Guid actorId, IClock clock)
    {
        if (Status != StatusDraft)
            throw new InvalidOperationException("Only draft payment proposals can be rejected.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A rejection reason is required.", nameof(reason));

        Status = StatusRejected;
        DecidedBy = actorId;
        DecidedAt = clock.UtcNow;
        DecisionReason = reason.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Cancel(Guid actorId, IClock clock)
    {
        if (Status != StatusDraft)
            throw new InvalidOperationException("Only draft payment proposals can be cancelled.");

        Status = StatusCancelled;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }
}
