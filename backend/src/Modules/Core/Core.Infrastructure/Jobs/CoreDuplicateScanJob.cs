using Construction.Core.Contracts;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_duplicate_scan</c>): runs nightly at 02:30 in the tenant's timezone.
/// Scans parties and materials for duplicate pairs and notifies <c>COR_DUPLICATE_SUGGESTIONS</c>
/// when open suggestions exist.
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
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<CoreDuplicateScanJob>>();

        var scanResult = await duplicates.ScanAsync(cancellationToken).ConfigureAwait(false);
        if (!scanResult.IsSuccess)
        {
            throw new InvalidOperationException(
                $"Duplicate scan failed for tenant {context.TenantId.Value}: {scanResult.Error.Code}");
        }

        var openResult = await duplicates.ListAsync("open", partyId: null, cancellationToken).ConfigureAwait(false);
        var partyOpenCount = openResult.IsSuccess ? openResult.Value.Count : 0;

        var materialDuplicateCount = await CountMaterialDuplicatesAsync(db, cancellationToken).ConfigureAwait(false);
        var today = CoreJobSupport.TenantToday(context.Clock.UtcNow, context.TimeZoneId);
        var dateKey = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        if (partyOpenCount > 0)
        {
            await CoreJobSupport.NotifyPermissionHoldersAsync(
                _scopeFactory,
                scope.ServiceProvider,
                context.TenantId,
                CorePermissions.PartyMerge,
                TemplateSuggestions,
                dateKey,
                "/core/parties?tab=duplicates",
                "party_duplicate_candidate",
                null,
                new Dictionary<string, object?>
                {
                    ["count"] = partyOpenCount
                },
                logger,
                cancellationToken).ConfigureAwait(false);
        }

        if (materialDuplicateCount > 0)
        {
            await CoreJobSupport.NotifyPermissionHoldersAsync(
                _scopeFactory,
                scope.ServiceProvider,
                context.TenantId,
                CorePermissions.MaterialMerge,
                TemplateSuggestions,
                $"mat:{dateKey}",
                "/core/materials?tab=duplicates",
                "material_duplicate_candidate",
                null,
                new Dictionary<string, object?>
                {
                    ["count"] = materialDuplicateCount
                },
                logger,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<int> CountMaterialDuplicatesAsync(CoreDbContext db, CancellationToken ct)
    {
        var materials = await db.Materials
            .AsNoTracking()
            .Where(m => m.MergedIntoId == null && m.Status != MaterialStatus.Inactive)
            .Select(m => new { m.CategoryId, m.NameAr, m.NameEn })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var dupCount = 0;
        foreach (var group in materials.GroupBy(m => m.CategoryId))
        {
            var seenAr = new HashSet<string>(StringComparer.Ordinal);
            var seenEn = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in group)
            {
                var ar = MaterialNormalization.Normalize(item.NameAr);
                var en = MaterialNormalization.Normalize(item.NameEn);
                var isDup = (!string.IsNullOrEmpty(ar) && !seenAr.Add(ar))
                    || (!string.IsNullOrEmpty(en) && !seenEn.Add(en));
                if (isDup)
                {
                    dupCount++;
                }
            }
        }

        return dupCount;
    }
}
