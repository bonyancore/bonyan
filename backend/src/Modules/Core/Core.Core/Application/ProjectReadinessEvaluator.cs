using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;

namespace Construction.Core.Core.Application;

public sealed record ReadinessEvaluation(string Provider, ReadinessCheckDto Check)
{
    public bool IsBlocker =>
        Check.Severity == ReadinessSeverities.Blocker && Check.Result == ReadinessResults.Fail;
}

public sealed record ReadinessResult(IReadOnlyList<ReadinessEvaluation> Checks)
{
    public IReadOnlyList<ReadinessEvaluation> Blockers => [.. Checks.Where(c => c.IsBlocker)];

    public IReadOnlyList<ReadinessEvaluation> Warnings =>
        [.. Checks.Where(c => !c.IsBlocker && c.Check.Result == ReadinessResults.Fail)];

    public bool AllPass => Checks.All(c => c.Check.Result != ReadinessResults.Fail);
}

/// <summary>
/// Runs every registered <see cref="IReadinessProvider"/> and merges the results. The providers run
/// one at a time because they may share the request's database context.
/// </summary>
public sealed class ProjectReadinessEvaluator(IEnumerable<IReadinessProvider> providers)
{
    public async Task<ReadinessResult> EvaluateAsync(Guid projectId, CancellationToken ct = default)
    {
        var results = new List<ReadinessEvaluation>();
        foreach (var provider in providers)
        {
            var checks = await provider.EvaluateAsync(projectId, ct).ConfigureAwait(false);
            results.AddRange(checks.Select(c => new ReadinessEvaluation(provider.ProviderName, c)));
        }

        return new ReadinessResult(results);
    }
}
