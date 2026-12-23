using Construction.Core.Contracts;
using Construction.Core.Core.Application.Ports;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_seed_apply</c>): on-demand job that runs <see cref="ISeedService"/>
/// idempotently for a tenant.
/// </summary>
public sealed class CoreSeedApplyJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_seed_apply";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => null;

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var seedService = scope.ServiceProvider.GetRequiredService<ISeedService>();
        var result = await seedService.RunAsync(Guid.Empty, seedName: null, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(
                $"Core seed apply failed for tenant {context.TenantId.Value}: {result.Error.Code}");
        }
    }
}
