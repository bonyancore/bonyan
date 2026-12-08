using System.Text.Json;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Each module implements this to take part in the project activation readiness check (BR-COR-15).
/// Register it as a scoped <c>IReadinessProvider</c> in the module's infrastructure registration.
/// Providers are called one after another within the request scope.
/// </summary>
public interface IReadinessProvider
{
    /// <summary>core, contracts, cost, planning or platform.</summary>
    string ProviderName { get; }

    Task<IReadOnlyList<ReadinessCheckDto>> EvaluateAsync(Guid projectId, CancellationToken ct = default);
}

/// <param name="CheckKey">Unique per project, e.g. <c>core.client_set</c>.</param>
/// <param name="StepKey">Setup step the check belongs to.</param>
/// <param name="Severity"><c>blocker</c> or <c>warning</c>.</param>
/// <param name="Result"><c>pass</c>, <c>fail</c> or <c>not_applicable</c>.</param>
public sealed record ReadinessCheckDto(
    string CheckKey, string StepKey, string Severity,
    string Result, string MessageCode,
    JsonDocument? Params = null);
