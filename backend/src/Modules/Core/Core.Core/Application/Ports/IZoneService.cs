using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IZoneService
{
    Task<Result<IReadOnlyList<ZoneSummary>>> GenerateFloorsAsync(
        Guid actorId,
        Guid projectId,
        GenerateFloorsRequest request,
        CancellationToken ct = default);

    Task<Result<ZoneSummary>> CreateAsync(
        Guid actorId,
        CreateZoneRequest request,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ZoneSummary>>> GetTreeAsync(
        Guid projectId,
        CancellationToken ct = default);

    Task<Result<ZoneSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<ZoneSummary>> RenameAsync(
        Guid id,
        string nameAr,
        string? nameEn,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ZoneSummary>> ArchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ZoneSummary>> MoveAsync(
        Guid id,
        MoveZoneRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);
}
