using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.DailyReports;

public interface IDailyReportService
{
    Task<Result<DailyReportDto>> CreateAsync(Guid actorId, CreateDailyReportRequest request, CancellationToken ct = default);
    Task<Result<DailyReportDto>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<DailyReportDto>>> ListAsync(Guid projectId, CancellationToken ct = default);
    Task<Result<DailyReportDto>> EditAsync(Guid actorId, Guid id, uint? version, EditDailyReportRequest request, CancellationToken ct = default);
    Task<Result<DailyReportDto>> SubmitAsync(Guid actorId, Guid id, uint? version, CancellationToken ct = default);
    Task<Result<DailyReportDto>> ReviewAsync(Guid actorId, Guid id, uint? version, bool returned, string? note, CancellationToken ct = default);
    Task<Result<DailyReportDto>> ReopenAsync(Guid actorId, Guid id, uint? version, string? note, CancellationToken ct = default);
    Task<int> LockDueReportsAsync(CancellationToken ct = default);
}
