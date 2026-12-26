using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Approvals;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// PLT-216b approval reminder and escalation job. Runs hourly per tenant, uses TimeProvider in the
/// processor and is idempotent because overdue step timestamps gate each emission.
/// </summary>
public sealed class ApprovalEscalationJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider? clock = null) : IJob
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string ModuleCode => "platform";

    public string JobName => "platform_approval_escalation";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<ApprovalEscalationProcessor>();
        await processor.ProcessTenantAsync(context.TenantId.Value, _clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
    }
}
