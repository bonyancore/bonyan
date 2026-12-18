using System.Globalization;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Contracts.Infrastructure.Jobs;

/// <summary>
/// Spec 09 §9 (<c>guarantee_expiry_scan</c>): daily 06:00 per-tenant scan that updates
/// reducing advance guarantees, transitions <c>expiring</c>/<c>expired</c>, emits
/// <c>contracts.guarantee.expiring.v1</c> at 30/7 days, and enqueues <c>con.guarantee.expiring</c>
/// and daily <c>con.guarantee.expired</c> notification intents (BR-CON-20, §11).
/// </summary>
public sealed class GuaranteeExpiryScanJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "guarantee_expiry_scan";
    public const string TemplateExpiring = "con.guarantee.expiring";
    public const string TemplateExpired = "con.guarantee.expired";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 6 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var notificationGateway = scope.ServiceProvider.GetService<IContractsNotificationGateway>();

        var now = context.Clock.UtcNow;
        var today = ResolveTenantToday(now, context.TimeZoneId);

        var guarantees = await db.Guarantees
            .Where(g => g.Status == GuaranteeStatus.Active
                        || g.Status == GuaranteeStatus.Expiring
                        || g.Status == GuaranteeStatus.Expired)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (guarantees.Count == 0)
        {
            return;
        }

        var contractIds = guarantees
            .Where(g => g.ReducesWithAdvance)
            .Select(g => g.ContractId)
            .Distinct()
            .ToArray();

        var contractsById = contractIds.Length > 0
            ? await db.Contracts
                .AsNoTracking()
                .Include(c => c.Versions)
                .Where(c => contractIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, cancellationToken)
                .ConfigureAwait(false)
            : new Dictionary<Guid, ClientContract>();

        var outbox = new EfOutboxWriter(db, tenantContext);
        var notifications = new List<ContractsNotificationRequest>();

        foreach (var guarantee in guarantees)
        {
            if (guarantee.ReducesWithAdvance && contractsById.TryGetValue(guarantee.ContractId, out var contract))
            {
                var (advanceOutstanding, advanceReceived) =
                    await GuaranteeService.ComputeRelease1AdvanceTotalsAsync(db, contract, cancellationToken)
                        .ConfigureAwait(false);
                guarantee.ApplyAdvanceReduction(advanceOutstanding, advanceReceived, Guid.Empty, now);
            }

            var outcome = guarantee.EvaluateExpiryScan(today, now);
            if (outcome.EmitExpiringAlert)
            {
                outbox.Publish(
                    new GuaranteeExpiringV1(
                        guarantee.Id,
                        guarantee.ContractId,
                        guarantee.ProjectId,
                        guarantee.GuaranteeType.ToDbString(),
                        guarantee.CurrentAmount,
                        guarantee.ExpiryDate,
                        outcome.DaysLeft),
                    projectId: guarantee.ProjectId);

                var window = outcome.DaysLeft <= 7 ? "7" : "30";
                notifications.Add(new ContractsNotificationRequest(
                    context.TenantId.Value,
                    TemplateExpiring,
                    $"{guarantee.Id:N}:{window}",
                    ContractsPermissions.GuaranteeView,
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["no"] = guarantee.GuaranteeNumber,
                        ["days"] = outcome.DaysLeft
                    },
                    $"/contracts/{guarantee.ContractId}/guarantees/{guarantee.Id}",
                    "guarantee",
                    guarantee.Id,
                    guarantee.ProjectId,
                    Priority: "normal",
                    DedupeKey: $"con.guarantee.expiring:{guarantee.Id:N}:{window}"));
            }
            else if (outcome.IsExpired)
            {
                notifications.Add(new ContractsNotificationRequest(
                    context.TenantId.Value,
                    TemplateExpired,
                    $"{guarantee.Id:N}:{today:yyyy-MM-dd}",
                    ContractsPermissions.GuaranteeManage,
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["no"] = guarantee.GuaranteeNumber,
                        ["expiryDate"] = guarantee.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    },
                    $"/contracts/{guarantee.ContractId}/guarantees/{guarantee.Id}",
                    "guarantee",
                    guarantee.Id,
                    guarantee.ProjectId,
                    Priority: "critical",
                    DedupeKey: $"con.guarantee.expired:{guarantee.Id:N}:{today:yyyy-MM-dd}"));
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (notificationGateway is not null)
        {
            foreach (var notification in notifications)
            {
                await notificationGateway.EnqueueByPermissionAsync(notification, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    internal static DateOnly ResolveTenantToday(DateTimeOffset utcNow, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, tz).DateTime);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return DateOnly.FromDateTime(utcNow.UtcDateTime);
    }
}

