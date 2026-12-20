using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// G16: one actual cash receipt against a receivable. A receivable can have several
/// partial receipts until the collected amount reaches the expected amount.
/// </summary>
public sealed class ReceivableReceipt
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ReceivableId { get; private set; }
    public DateOnly ReceivedDate { get; private set; }
    public decimal AmountBase { get; private set; }
    public Guid ActorId { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private ReceivableReceipt() { }

    public static ReceivableReceipt Create(
        Guid tenantId,
        Guid projectId,
        Guid receivableId,
        DateOnly receivedDate,
        decimal amountBase,
        Guid actorId,
        DateTimeOffset occurredAt,
        string? notes = null)
    {
        if (amountBase <= 0m)
            throw new DomainRuleViolation(
                CashErrorCodes.InvalidReceiptAmount, CashErrorCodes.English(CashErrorCodes.InvalidReceiptAmount));

        return new ReceivableReceipt
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            ReceivableId = receivableId,
            ReceivedDate = receivedDate,
            AmountBase = amountBase,
            ActorId = actorId,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            OccurredAt = occurredAt
        };
    }
}
