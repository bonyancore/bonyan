using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IMeasurementService
{
    Task<Result<IReadOnlyList<MeasurementSheetDto>>> ListByContractAsync(
        Guid actorId,
        Guid contractId,
        CancellationToken ct = default);

    Task<Result<MeasurementSheetDto>> CreateAsync(
        Guid contractId,
        Guid actorId,
        CreateMeasurementSheetRequest request,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<MeasurementLineDto>>> GetLinesAsync(
        Guid actorId,
        Guid sheetId,
        bool overBoqOnly = false,
        CancellationToken ct = default);

    Task<Result<MeasurementLineDto>> UpdateLineAsync(
        Guid sheetId,
        Guid lineId,
        Guid actorId,
        UpdateMeasurementLineRequest request,
        bool canCorrectNegative,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<MeasurementLineDto>>> ApplySuggestionsAsync(
        Guid sheetId,
        Guid actorId,
        ApplySuggestionsRequest? request,
        CancellationToken ct = default);

    Task<Result<MeasurementLineDto>> VerifyLineAsync(
        Guid sheetId,
        Guid lineId,
        Guid actorId,
        CancellationToken ct = default);

    Task<Result<MeasurementSheetDto>> VerifyAsync(
        Guid sheetId,
        Guid actorId,
        VerifyMeasurementSheetRequest? request,
        CancellationToken ct = default);

    Task<Result<MeasurementSheetDto>> ReopenAsync(
        Guid sheetId,
        Guid actorId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<MeasurementSheetRevisionDto>>> GetRevisionsAsync(
        Guid actorId,
        Guid sheetId,
        CancellationToken ct = default);
}
