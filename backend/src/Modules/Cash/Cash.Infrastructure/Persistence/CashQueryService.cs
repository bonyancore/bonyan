using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence;

/// <summary>
/// Infrastructure implementation of <see cref="ICashQuery"/>.
/// All reads are <c>AsNoTracking</c> and tenant-scoped via EF global filters.
/// </summary>
internal sealed class CashQueryService(CashDbContext db) : ICashQuery
{
    // ── Receivables ──────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<ReceivableDto> Items, bool HasMore)> ListReceivablesAsync(
        Guid tenantId,
        Guid? projectId,
        bool? pendingOnly,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId);

        if (projectId.HasValue)
            query = query.Where(r => r.ProjectId == projectId.Value);

        if (pendingOnly == true)
            query = query.Where(r => !r.Received);

        var raw = await query
            .OrderBy(r => r.ExpectedDate).ThenBy(r => r.Id)
            .Take(pageSize + 1)
            .Select(r => new ReceivableDto(
                r.Id, r.ProjectId, r.SourceType, r.SourceId, r.SourceVersion, r.SourceParentId,
                r.ExpectedDate, r.AmountBase, r.Currency, r.ProbabilityPct, r.Confidence,
                r.Received, r.ReceivedDate, r.ReceivedAmountBase, r.Notes,
                r.CreatedAt, r.UpdatedAt, r.RowVersion))
            .ToListAsync(ct);

        var hasMore = raw.Count > pageSize;
        return (raw.Take(pageSize).ToList(), hasMore);
    }

    public async Task<ReceivableDto?> GetReceivableAsync(
        Guid tenantId, Guid id, CancellationToken ct = default)
    {
        return await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Id == id)
            .Select(r => new ReceivableDto(
                r.Id, r.ProjectId, r.SourceType, r.SourceId, r.SourceVersion, r.SourceParentId,
                r.ExpectedDate, r.AmountBase, r.Currency, r.ProbabilityPct, r.Confidence,
                r.Received, r.ReceivedDate, r.ReceivedAmountBase, r.Notes,
                r.CreatedAt, r.UpdatedAt, r.RowVersion))
            .FirstOrDefaultAsync(ct);
    }

    // ── Payables ─────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<PayableDto> Items, bool HasMore)> ListPayablesAsync(
        Guid tenantId,
        Guid? projectId,
        bool? pendingOnly,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId);

        if (projectId.HasValue)
            query = query.Where(p => p.ProjectId == projectId.Value);

        if (pendingOnly == true)
            query = query.Where(p => !p.Paid);

        var raw = await query
            .OrderBy(p => p.DueDate).ThenBy(p => p.Priority).ThenBy(p => p.Id)
            .Take(pageSize + 1)
            .Select(p => new PayableDto(
                p.Id, p.ProjectId, p.SourceType, p.SourceId, p.SourceVersion,
                p.DueDate, p.AmountBase, p.Currency, p.Priority, p.PaymentTerms,
                p.Status, p.PreviousStatus, p.DisputedReason,
                p.PlannedPayDate, p.ProposedPayDate, p.ProposedPayReason, p.PlannedPayReason,
                p.Paid, p.PaidDate, p.PaidAmountBase, p.Notes,
                p.CreatedAt, p.UpdatedAt, p.RowVersion))
            .ToListAsync(ct);

        var hasMore = raw.Count > pageSize;
        return (raw.Take(pageSize).ToList(), hasMore);
    }

    public async Task<PayableDto?> GetPayableAsync(
        Guid tenantId, Guid id, CancellationToken ct = default)
    {
        return await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Id == id)
            .Select(p => new PayableDto(
                p.Id, p.ProjectId, p.SourceType, p.SourceId, p.SourceVersion,
                p.DueDate, p.AmountBase, p.Currency, p.Priority, p.PaymentTerms,
                p.Status, p.PreviousStatus, p.DisputedReason,
                p.PlannedPayDate, p.ProposedPayDate, p.ProposedPayReason, p.PlannedPayReason,
                p.Paid, p.PaidDate, p.PaidAmountBase, p.Notes,
                p.CreatedAt, p.UpdatedAt, p.RowVersion))
            .FirstOrDefaultAsync(ct);
    }
}
