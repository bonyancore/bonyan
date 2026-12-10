using Construction.Cash.Contracts.Dtos;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>
/// Read-only query port for cash receivables and payables list/detail views.
/// Declared in Core; implemented in Infrastructure. The API layer depends only on this
/// interface — never on CashDbContext directly (layer isolation per Spec 20 §6).
/// </summary>
public interface ICashQuery
{
    // ── Receivables ──────────────────────────────────────────────────────────

    Task<(IReadOnlyList<ReceivableDto> Items, bool HasMore)> ListReceivablesAsync(
        Guid tenantId,
        Guid? projectId,
        bool? pendingOnly,
        int pageSize,
        CancellationToken ct = default);

    Task<ReceivableDto?> GetReceivableAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default);

    // ── Payables ─────────────────────────────────────────────────────────────

    Task<(IReadOnlyList<PayableDto> Items, bool HasMore)> ListPayablesAsync(
        Guid tenantId,
        Guid? projectId,
        bool? pendingOnly,
        int pageSize,
        CancellationToken ct = default);

    Task<PayableDto?> GetPayableAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default);
}
