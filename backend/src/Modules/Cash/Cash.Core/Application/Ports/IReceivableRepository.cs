using Construction.Cash.Core.Domain;

namespace Construction.Cash.Core.Application.Ports;

public interface IReceivableRepository
{
    Task<Receivable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default);
    Task<Receivable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default);
    Task AddAsync(Receivable receivable, CancellationToken ct = default);
    Task UpdateAsync(Receivable receivable, CancellationToken ct = default);
    Task RemoveAsync(Receivable receivable, CancellationToken ct = default);
}

public interface IPayableRepository
{
    Task<Payable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default);
    Task<Payable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default);
    Task AddAsync(Payable payable, CancellationToken ct = default);
    Task UpdateAsync(Payable payable, CancellationToken ct = default);
    Task RemoveAsync(Payable payable, CancellationToken ct = default);
}
