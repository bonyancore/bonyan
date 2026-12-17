using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Purges resolved dead-letter rows older than 1 year (BR-PLT-66). Runs daily per tenant.
/// </summary>
public sealed class DeadLetterPurgeJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const int BatchSize = 1_000;
    public static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => "platform";

    public string JobName => "platform_dead_letter_purge";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 3 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IDeadLetterStore>();
        var cutoff = context.Clock.UtcNow - Retention;
        await store.PurgeResolvedAsync(context.TenantId.Value, cutoff, BatchSize, cancellationToken)
            .ConfigureAwait(false);
    }
}
