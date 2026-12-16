using System.Data;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Scheduled nightly full-chain verification job (Spec 01 §6.4 BR-PLT-33 &amp; §9 <c>platform_audit_chain_verify</c>).
/// Runs at 03:00 daily in the tenant's configured timezone (UTC fallback) via <see cref="JobSchedulerHostedService"/>.
/// Verifies the full hash chain from Genesis (<c>from = null, to = null</c>); on failure logs a critical alert
/// and enqueues a <c>platform.audit_chain_broken</c> outbox event.
/// </summary>
public sealed class AuditChainVerifyJob : IJob
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AuditOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<AuditChainVerifyJob> _logger;

    public AuditChainVerifyJob(
        IServiceScopeFactory scopeFactory,
        IOptions<AuditOptions>? options,
        IClock clock,
        ILogger<AuditChainVerifyJob> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _options = options?.Value ?? new AuditOptions();
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string ModuleCode => "platform";

    public string JobName => "platform_audit_chain_verify";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => _options.VerifyJobTimeout;

    /// <summary>Nightly at 03:00 in tenant timezone (supported by existing hand-written <c>CronSchedule.Parse</c>).</summary>
    public string? Cron => "0 3 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var tenantId = context.TenantId.Value;
        if (tenantId == Guid.Empty)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("Skipping {JobName}: no TenantId supplied in JobContext.", JobName);
            }

            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var queryService = scope.ServiceProvider.GetRequiredService<IAuditQueryService>();
        var result = await queryService
            .VerifyChainAsync(tenantId, from: null, to: null, cancellationToken)
            .ConfigureAwait(false);

        if (result.Ok)
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Audit chain verification succeeded for tenant {TenantId}: checked {CheckedCount} rows (seq {StartSeq}..{EndSeq}).",
                    tenantId,
                    result.CheckedCount,
                    result.RangeStartSeq,
                    result.RangeEndSeq);
            }

            return;
        }

        var reason = result.FailureReason ?? "unknown_chain_break";
        if (_logger.IsEnabled(LogLevel.Critical))
        {
            _logger.LogCritical(
                "AUDIT CHAIN INTEGRITY FAILURE for tenant {TenantId}: first_broken_id={FirstBrokenId}, reason={FailureReason}, checked={CheckedCount}, seq={StartSeq}..{EndSeq}.",
                tenantId,
                result.FirstBrokenId,
                reason,
                result.CheckedCount,
                result.RangeStartSeq,
                result.RangeEndSeq);
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();

        using var tenantScope = tenantSetter.BeginScope(TenantId.From(tenantId));
        var alertEvent = new AuditChainBrokenEvent(
            TenantId: tenantId,
            FirstBrokenId: result.FirstBrokenId,
            FailureReason: reason,
            CheckedCount: result.CheckedCount,
            RangeStartSeq: result.RangeStartSeq,
            RangeEndSeq: result.RangeEndSeq,
            DetectedAtUtc: _clock.UtcNow);

        var tx = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            .ConfigureAwait(false);
        var commitAttempted = false;
        var committed = false;
        Exception? primaryException = null;

        try
        {
            await outbox.PublishAsync(
                alertEvent,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            commitAttempted = true;
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            committed = true;
        }
        catch (Exception ex)
        {
            primaryException = ex;
            if (!commitAttempted)
            {
                try
                {
                    await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Preserve primary exception.
                }
            }

            throw;
        }
        finally
        {
            try
            {
                await tx.DisposeAsync().ConfigureAwait(false);
            }
            catch when (primaryException is not null || !committed)
            {
            }
        }
    }
}
