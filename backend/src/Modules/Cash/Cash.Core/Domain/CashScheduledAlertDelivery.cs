namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-208 idempotency claim: one row per (tenant, alert type, entity, tenant-local day).
/// The unique index makes a repeated scan on the same day skip the already-sent alert.
/// </summary>
public sealed class CashScheduledAlertDelivery
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string AlertType { get; private set; } = default!;
    public Guid EntityId { get; private set; }
    public DateOnly AlertDate { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private CashScheduledAlertDelivery() { }

    public static CashScheduledAlertDelivery Create(
        Guid tenantId,
        string alertType,
        Guid entityId,
        DateOnly alertDate,
        DateTimeOffset createdAt)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        }
        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("EntityId is required.", nameof(entityId));
        }
        if (string.IsNullOrWhiteSpace(alertType))
        {
            throw new ArgumentException("AlertType is required.", nameof(alertType));
        }
        if (alertDate == default)
        {
            throw new ArgumentException("AlertDate is required.", nameof(alertDate));
        }

        return new CashScheduledAlertDelivery
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            AlertType = alertType.Trim(),
            EntityId = entityId,
            AlertDate = alertDate,
            CreatedAt = createdAt
        };
    }
}
