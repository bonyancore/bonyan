using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Planning.Core.Application.Progress;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Planning.Infrastructure.Jobs;

/// <summary>Writes the daily planned, reported and verified progress snapshot per project (S-curve).</summary>
public sealed class PlanningProgressSnapshotJob(
    IServiceScopeFactory scopeFactory,
    ILogger<PlanningProgressSnapshotJob> logger) : IJob
{
    public const string Name = "planning_progress_snapshot";

    public string ModuleCode => "planning";
    public string JobName => Name;
    public string Queue => JobQueues.Default;
    public TimeSpan Timeout => TimeSpan.FromMinutes(10);
    public string? Cron => "0 23 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(context.TenantId.Value));
        var service = scope.ServiceProvider.GetRequiredService<IProgressSnapshotService>();
        var captured = await service.CaptureDailyAsync(cancellationToken).ConfigureAwait(false);
        if (captured > 0 && logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Captured {Count} progress snapshot(s) for tenant {TenantId}.",
                captured, context.TenantId.Value);
    }
}
