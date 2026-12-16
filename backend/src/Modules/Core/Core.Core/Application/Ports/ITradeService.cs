using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface ITradeService
{
    Task<Result<IReadOnlyList<TradeSummary>>> ListTradesAsync(
        bool? isEnabled = null, CancellationToken ct = default);

    /// <summary>Adds a tenant trade. The code must be unique inside the tenant.</summary>
    Task<Result<TradeSummary>> CreateTradeAsync(
        Guid actorId, CreateTradeRequest request, CancellationToken ct = default);

    /// <summary>Edits a tenant trade. The code cannot change (BR-COR-30).</summary>
    Task<Result<TradeSummary>> UpdateTradeAsync(
        Guid id, Guid actorId, UpdateTradeRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<TemplateSummary>>> ListTemplatesAsync(
        string? projectType = null, CancellationToken ct = default);

    Task<Result<TemplateDetail>> GetTemplateAsync(Guid templateId, CancellationToken ct = default);

    /// <summary>Adds a tenant template with its items. The code must be unique inside the tenant.</summary>
    Task<Result<TemplateSummary>> CreateTemplateAsync(
        Guid actorId, CreateTradeTemplateRequest request, CancellationToken ct = default);

    /// <summary>Edits a template header and switches it on or off (BR-COR-30).</summary>
    Task<Result<TemplateSummary>> UpdateTemplateAsync(
        Guid id, Guid actorId, UpdateTradeTemplateRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default);

    /// <summary>Replaces the template items; an item that already made work packages cannot be dropped.</summary>
    Task<Result<TemplateDetail>> ReplaceTemplateItemsAsync(
        Guid id, Guid actorId, ReplaceTemplateItemsRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ApplyTemplateResult>> ApplyTemplateAsync(
        Guid projectId, Guid actorId, ApplyTemplateRequest request, CancellationToken ct = default);

    /// <summary>The cached checks (live, without saving, when nothing is cached yet).</summary>
    Task<Result<ReadinessSummary>> GetReadinessAsync(
        Guid projectId, CancellationToken ct = default);

    /// <summary>Runs every provider, refreshes the cache and the setup steps.</summary>
    Task<Result<ReadinessSummary>> EvaluateReadinessAsync(
        Guid projectId, Guid actorId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<SetupStepSummary>>> GetSetupStepsAsync(
        Guid projectId, CancellationToken ct = default);

    /// <summary><paramref name="action"/> is complete, skip or reopen (BR-COR-14).</summary>
    Task<Result<IReadOnlyList<SetupStepSummary>>> ChangeSetupStepAsync(
        Guid projectId, Guid actorId, string stepKey, string action, string? reason = null,
        CancellationToken ct = default);
}
