using Construction.Core.Contracts;
using Construction.Core.Core.Application;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Readiness;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_readiness_refresh</c>): runs every 15 minutes for projects in <c>setup</c>
/// touched in the last 24 hours, re-evaluating readiness checks and refreshing the cache.
/// </summary>
public sealed class CoreReadinessRefreshJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_readiness_refresh";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "*/15 * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var evaluator = scope.ServiceProvider.GetRequiredService<ProjectReadinessEvaluator>();
        var now = context.Clock.UtcNow;
        var cutoff = now.UtcDateTime.AddDays(-1);

        var projectIds = await db.Projects
            .AsNoTracking()
            .Where(p => p.Status == ProjectStatus.Setup && p.UpdatedAt >= cutoff)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var projectId in projectIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await evaluator.EvaluateAsync(projectId, cancellationToken).ConfigureAwait(false);
            await ReadinessCache.StageAsync(db, context.TenantId, projectId, result, now, cancellationToken)
                .ConfigureAwait(false);
        }

        if (projectIds.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
