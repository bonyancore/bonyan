using Construction.Kernel;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Domain.RequestsForQuotation;

namespace Construction.Procurement.Core.Application.Ports;

public interface IRfqService
{
    Task<Result<RfqDetails>> CreateAsync(Guid actorId, CreateRfqRequest request, CancellationToken ct = default);
    Task<Result<RfqListPage>> ListAsync(Guid projectId, string? status, int page, int pageSize, CancellationToken ct = default);
    Task<Result<RfqDetails>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<RfqDetails>> AddInvitationAsync(Guid id, Guid actorId, CreateRfqInvitationRequest request, CancellationToken ct = default);
    Task<Result<RfqDetails>> SendAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<RfqDetails>> CaptureQuoteAsync(Guid id, Guid supplierId, Guid actorId, CaptureQuoteRequest request, bool mayCaptureLate, CancellationToken ct = default);
    Task<Result<RfqDetails>> ReviseQuoteAsync(Guid id, Guid quoteId, Guid actorId, CaptureQuoteRequest request, bool mayCaptureLate, CancellationToken ct = default);
    Task<Result<RfqDetails>> ExtendDeadlineAsync(Guid id, Guid actorId, ExtendRfqDeadlineRequest request, CancellationToken ct = default);
    Task<Result<RfqDetails>> CloseAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<RfqDetails>> ReopenAsync(Guid id, Guid actorId, ReopenRfqRequest request, CancellationToken ct = default);
    Task<Result<QuoteComparisonResult>> CompareAsync(Guid id, CancellationToken ct = default);
    Task<Result<RfqDetails>> FreezeComparisonAsync(Guid id, CancellationToken ct = default);
    Task<Result<RfqDetails>> AwardAsync(Guid id, Guid actorId, AwardRfqRequest request, CancellationToken ct = default);
    Task<Result<RfqDetails>> CancelAsync(Guid id, string reason, CancellationToken ct = default);
}
