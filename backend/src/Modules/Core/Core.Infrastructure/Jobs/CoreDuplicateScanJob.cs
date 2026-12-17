using Construction.Core.Contracts;
using Construction.Core.Core.Application.Ports;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_duplicate_scan</c>): runs nightly at 02:30 in the tenant's timezone.
/// Scans parties for duplicate pairs and notifies <c>COR_DUPLICATE_SUGGESTIONS</c> when open
/// suggestions exist.
/// </summary>
public sealed class CoreDuplicateScanJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_duplicate_scan";
    public const string TemplateSuggestions = "COR_DUPLICATE_SUGGESTIONS";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => "30 2 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var duplicates = scope.ServiceProvider.GetRequiredService<IPartyDuplicateService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<CoreDuplicateScanJob>>();

        var scanResult = await duplicates.ScanAsync(cancellationToken).ConfigureAwait(false);
        if (!scanResult.IsSuccess)
        {
            throw new InvalidOperationException(
                $"Duplicate scan failed for tenant {context.TenantId.Value}: {scanResult.Error.Code}");
        }

        var openResult = await duplicates.ListAsync("open", partyId: null, cancellationToken).ConfigureAwait(false);
        if (!openResult.IsSuccess || openResult.Value.Count == 0)
        {
            return;
        }

        var today = CoreJobSupport.TenantToday(context.Clock.UtcNow, context.TimeZoneId);
        await CoreJobSupport.NotifyPermissionHoldersAsync(
            _scopeFactory,
            scope.ServiceProvider,
            context.TenantId,
            CorePermissions.PartyMerge,
            TemplateSuggestions,
            today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            "/core/parties?tab=duplicates",
            "party_duplicate_candidate",
            null,
            new Dictionary<string, object?>
            {
                ["count"] = openResult.Value.Count
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }
}
