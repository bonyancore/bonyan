using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.Settings;

public interface IPlanningSettingsService
{
    /// <summary>Effective settings for internal callers (job and report submission fallbacks).</summary>
    Task<PlanningSettingsDto> GetEffectiveAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Settings read guarded by project access and schedule view permission.</summary>
    Task<Result<PlanningSettingsDto>> GetAsync(Guid projectId, CancellationToken ct = default);

    Task<Result<PlanningSettingsDto>> UpdateAsync(Guid actorId, Guid projectId, uint? expectedRowVersion,
        UpdatePlanningSettingsRequest request, CancellationToken ct = default);
}
