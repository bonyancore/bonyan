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
/// BR-COR-15: a provider that fails or does not answer within the timeout counts as a failed blocker.
/// Runs every registered <see cref="IReadinessProvider"/> and merges the results. The providers run
/// one at a time because they may share the request's database context.
/// </summary>
public sealed class ProjectReadinessEvaluator(
    IEnumerable<IReadinessProvider> providers, TimeSpan? providerTimeout = null)
{
    public const string ProviderUnavailable = "core.checklist.provider_unavailable";

    private readonly TimeSpan _timeout = providerTimeout ?? TimeSpan.FromSeconds(2);

    public async Task<ReadinessResult> EvaluateAsync(Guid projectId, CancellationToken ct = default)
    {
        var results = new List<ReadinessEvaluation>();
        foreach (var provider in providers)
        {
            var checks = await RunAsync(provider, projectId, ct).ConfigureAwait(false);
            results.AddRange(checks.Select(c => new ReadinessEvaluation(provider.ProviderName, c)));
        }

        return new ReadinessResult(results);
    }

    private async Task<IReadOnlyList<ReadinessCheckDto>> RunAsync(
        IReadinessProvider provider, Guid projectId, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeout);
        try
        {
            return await provider.EvaluateAsync(projectId, timeout.Token)
                .WaitAsync(_timeout, ct)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // any provider failure must block activation, not crash it
        catch (Exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return
            [
                new ReadinessCheckDto(
                    provider.ProviderName + ".provider_unavailable", SetupSteps.Review,
                    ReadinessSeverities.Blocker, ReadinessResults.Fail, ProviderUnavailable)
            ];
        }
    }
}
