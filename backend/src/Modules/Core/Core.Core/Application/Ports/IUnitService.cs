using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IUnitService
{
    Task<Result<IReadOnlyList<UnitSummary>>> ListAsync(
        string? dimension = null,
        bool? isActive = null,
        CancellationToken ct = default);

    Task<Result<UnitSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<UnitSummary>> CreateAsync(
        Guid actorId,
        CreateUnitRequest request,
        CancellationToken ct = default);

    Task<Result<UnitSummary>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateUnitRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<UnitSummary>> DeactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<UnitSummary>> ReactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<UnitConversionSummary>>> ListConversionsAsync(
        string? fromUnitCode = null,
        string? toUnitCode = null,
        Guid? materialId = null,
        CancellationToken ct = default);

    Task<Result<UnitConversionSummary>> AddConversionAsync(
        Guid actorId,
        CreateUnitConversionRequest request,
        CancellationToken ct = default);

    Task<Result<UnitConversionSummary>> UpdateConversionAsync(
        Guid id,
        Guid actorId,
        UpdateUnitConversionRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<bool>> DeleteConversionAsync(Guid id, CancellationToken ct = default);

    Task<Result<ConvertResult>> ConvertAsync(
        ConvertRequest request,
        CancellationToken ct = default);
}
