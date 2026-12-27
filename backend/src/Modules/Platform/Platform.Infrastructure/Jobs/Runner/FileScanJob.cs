using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Drives the upload → scan state machine for files left in <c>scanning</c>. The scan service
/// quarantines infected or timed-out files and marks clean files available, and both transitions
/// produce the <c>file.quarantined</c> / <c>file.available</c> notifications.
/// </summary>
public sealed class FileScanJob(
    IServiceScopeFactory scopeFactory,
    ILogger<FileScanJob> logger) : IJob
{
    public const string Name = "platform_file_scan";
    private const int BatchSize = 50;

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    private readonly ILogger<FileScanJob> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public string ModuleCode => "platform";

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => "* * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var files = scope.ServiceProvider.GetRequiredService<PostgresFileService>();
        var pending = await files.ListPendingScanIdsAsync(BatchSize, cancellationToken).ConfigureAwait(false);
        foreach (var fileId in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await files.ScanAsync(fileId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "File scan failed for file {FileId}.", fileId);
            }
        }
    }
}
