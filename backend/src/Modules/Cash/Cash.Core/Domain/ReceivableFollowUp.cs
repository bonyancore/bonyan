using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-207: a collection follow-up log entry for a receivable. Tracks the progress status,
/// notes and the next date on which the collection team should follow up.
/// </summary>
public sealed class ReceivableFollowUp
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ReceivableId { get; private set; }
    public string Status { get; private set; } = ReceivableFollowUpStatuses.Open;
    public string? Notes { get; private set; }
    public DateOnly? NextFollowUpDate { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long RowVersion { get; private set; }

    private ReceivableFollowUp() { }

    public static ReceivableFollowUp Create(
        Guid tenantId,
        Guid projectId,
        Guid receivableId,
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (receivableId == Guid.Empty)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableNotFound, CashErrorCodes.English(CashErrorCodes.ReceivableNotFound));

        var normalizedStatus = NormalizeStatus(status);
        return new ReceivableFollowUp
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            ReceivableId = receivableId,
            Status = normalizedStatus,
            Notes = Clean(notes),
            NextFollowUpDate = nextFollowUpDate,
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now,
            RowVersion = 0
        };
    }

    public void Update(
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        bool clearNextFollowUpDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (status is not null)
        {
            Status = NormalizeStatus(status);
        }

        if (notes is not null)
        {
            Notes = Clean(notes);
        }

        if (clearNextFollowUpDate)
        {
            NextFollowUpDate = null;
        }
        else if (nextFollowUpDate.HasValue)
        {
            NextFollowUpDate = nextFollowUpDate.Value;
        }

        UpdatedBy = actorId;
        UpdatedAt = now;
        RowVersion++;
    }

    private static string NormalizeStatus(string? status)
    {
        var normalized = string.IsNullOrWhiteSpace(status)
            ? ReceivableFollowUpStatuses.Open
            : status.Trim().ToLowerInvariant();
        if (!ReceivableFollowUpStatuses.IsValid(normalized))
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableFollowUpInvalidStatus,
                CashErrorCodes.English(CashErrorCodes.ReceivableFollowUpInvalidStatus));
        return normalized;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
