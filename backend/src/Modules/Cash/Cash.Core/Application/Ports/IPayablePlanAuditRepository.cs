using Construction.Cash.Core.Domain;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>CSH-201: stores and reads payable payment-date audit entries.</summary>
public interface IPayablePlanAuditRepository
{
    /// <summary>Stages the audit row on the current CashDbContext; the next SaveChanges commits it.</summary>
    Task RecordAsync(PayablePlanAudit audit, CancellationToken ct = default);

    Task<IReadOnlyList<PayablePlanAudit>> ListAsync(
        Guid tenantId, Guid payableId, CancellationToken ct = default);
}
