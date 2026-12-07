using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface ITradeService
{
    Task<Result<IReadOnlyList<TradeSummary>>> ListTradesAsync(
        bool? isActive = null, CancellationToken ct = default);

    Task<Result<IReadOnlyList<TemplateSummary>>> ListTemplatesAsync(
        string? projectType = null, CancellationToken ct = default);

    Task<Result<TemplateDetail>> GetTemplateAsync(Guid templateId, CancellationToken ct = default);

    Task<Result<ApplyTemplateResult>> ApplyTemplateAsync(
        Guid projectId, Guid actorId, ApplyTemplateRequest request, CancellationToken ct = default);

    Task<Result<ReadinessSummary>> EvaluateReadinessAsync(
        Guid projectId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<SetupStepSummary>>> GetSetupStepsAsync(
        Guid projectId, CancellationToken ct = default);
}
