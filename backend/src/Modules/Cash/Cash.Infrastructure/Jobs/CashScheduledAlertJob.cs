using System.Globalization;
using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cash.Infrastructure.Jobs;

/// <summary>
/// CSH-208 daily 07:00 tenant-scoped scan that detects overdue receivables (using the
/// effective expected date from <c>cash.receivable_date_overrides</c>), due or overdue
/// payables within the configured window, and maturing or overdue cheques. Each alert is
/// claimed in <c>cash.scheduled_alert_deliveries</c> before a notification is enqueued, so a
/// repeated or concurrent run on the same tenant-local day does not send duplicates.
/// </summary>
public sealed class CashScheduledAlertJob : IJob
{
    public const string Name = "cash_scheduled_alerts";
    public const string TemplateReceivableOverdue = "cash.receivable_overdue";
    public const string TemplatePayableDue = "cash.payable_due";
    public const string TemplateChequeDue = "cash.cheque_due";
    public const string PayableReminderDaysKey = "Cash:Alerts:PayableReminderDays";
    public const string ChequeReminderDaysKey = "Cash:Alerts:ChequeReminderDays";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _timeProvider;

    public CashScheduledAlertJob(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string ModuleCode => "cash";

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 7 * * *";

    public JobCatchUpPolicy CatchUpPolicy => JobCatchUpPolicy.LatestMissed;

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var tenantId = context.TenantId.Value;
        var now = _timeProvider.GetUtcNow();
        var today = ResolveTenantToday(now, context.TimeZoneId);
        var payableWindow = ReadReminderDays(PayableReminderDaysKey);
        var chequeWindow = ReadReminderDays(ChequeReminderDaysKey);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenantSetter = services.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = services.GetRequiredService<CashDbContext>();
        var logger = services.GetRequiredService<ILogger<CashScheduledAlertJob>>();
        var audience = services.GetService<INotificationAudienceResolver>();
        if (audience is null)
        {
            logger.LogWarning("Cash scheduled alert scan skipped: no notification audience resolver is registered.");
            return;
        }

        var candidates = await DetectAsync(db, tenantId, today, payableWindow, chequeWindow, cancellationToken)
            .ConfigureAwait(false);
        if (candidates.Count == 0)
        {
            return;
        }

        var audienceCache = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var permission = PermissionFor(candidate.AlertType);
            if (!audienceCache.TryGetValue(permission, out var users))
            {
                users = await audience
                    .ResolveUsersWithPermissionAsync(tenantId, permission, cancellationToken)
                    .ConfigureAwait(false);
                audienceCache[permission] = users;
            }

            if (users.Count == 0)
            {
                continue;
            }

            var delivery = CashScheduledAlertDelivery.Create(
                tenantId, candidate.AlertType, candidate.EntityId, candidate.AlertDate, now);
            db.ScheduledAlertDeliveries.Add(delivery);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                db.Entry(delivery).State = EntityState.Detached;
                continue;
            }

            var dedupeKey = CashScheduledAlertRules.DedupeKey(
                candidate.AlertType, candidate.EntityId, candidate.AlertDate);
            var intent = new NotificationIntent(
                IntentId: CashScheduledAlertRules.DeterministicIntentId(tenantId, dedupeKey),
                TemplateCode: TemplateFor(candidate.AlertType),
                Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
                Parameters: BuildParameters(candidate),
                Link: LinkFor(candidate.AlertType),
                EntityType: EntityTypeFor(candidate.AlertType),
                EntityId: candidate.EntityId,
                ProjectId: candidate.ProjectId,
                Priority: PriorityFor(candidate),
                DedupeKey: dedupeKey,
                ModuleCode: "cash");

            try
            {
                await NotificationEnqueueSupport.SendAsync(
                    _scopeFactory, tenantSetter, logger, tenantId, intent, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                // Do not keep a claim for a notification that was never enqueued.
                db.ScheduledAlertDeliveries.Remove(delivery);
                await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
    }

    internal static DateOnly ResolveTenantToday(DateTimeOffset utcNow, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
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

    private static async Task<IReadOnlyList<CashAlertCandidate>> DetectAsync(
        CashDbContext db,
        Guid tenantId,
        DateOnly today,
        int payableWindow,
        int chequeWindow,
        CancellationToken cancellationToken)
    {
        var candidates = new List<CashAlertCandidate>();

        var receivables = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && !r.Received && !r.WrittenOff)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (receivables.Count > 0)
        {
            var overrides = await db.ReceivableDateOverrides
                .AsNoTracking()
                .Where(o => o.TenantId == tenantId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var overridesByReceivable = overrides
                .GroupBy(o => o.ReceivableId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var receivable in receivables)
            {
                overridesByReceivable.TryGetValue(receivable.Id, out var receivableOverrides);
                var candidate = CashScheduledAlertRules.DetectReceivableOverdue(
                    receivable, receivableOverrides, today);
                if (candidate is not null)
                {
                    candidates.Add(candidate);
                }
            }
        }

        var payables = await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId
                        && !p.Paid
                        && p.Status != PayableStatuses.Cancelled
                        && p.Status != PayableStatuses.Disputed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var payable in payables)
        {
            var candidate = CashScheduledAlertRules.DetectPayableDue(payable, today, payableWindow);
            if (candidate is not null)
            {
                candidates.Add(candidate);
            }
        }

        var cheques = await db.Cheques
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId
                        && (c.Status == Cheque.StatusPending || c.Status == Cheque.StatusDeposited))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var cheque in cheques)
        {
            var candidate = CashScheduledAlertRules.DetectChequeDue(cheque, today, chequeWindow);
            if (candidate is not null)
            {
                candidates.Add(candidate);
            }
        }

        return candidates
            .OrderBy(c => c.AlertType, StringComparer.Ordinal)
            .ThenBy(c => c.EntityId)
            .ToList();
    }

    private int ReadReminderDays(string key)
    {
        var raw = _configuration[key];
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days >= 0)
        {
            return days;
        }

        return CashScheduledAlertRules.DefaultReminderDays;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };

    private static Dictionary<string, object?> BuildParameters(CashAlertCandidate candidate)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["amount"] = candidate.Amount,
            ["currency"] = candidate.Currency,
            ["dueDate"] = candidate.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reference"] = candidate.Reference
        };

        switch (candidate.AlertType)
        {
            case CashAlertTypes.ReceivableOverdue:
                parameters["daysOverdue"] = Math.Max(0, -candidate.DaysDelta);
                break;
            case CashAlertTypes.PayableDue:
                parameters["daysUntilDue"] = candidate.DaysDelta;
                parameters["status"] = candidate.Direction ?? PayableStatuses.Matched;
                break;
            case CashAlertTypes.ChequeDue:
                parameters["daysUntilDue"] = candidate.DaysDelta;
                parameters["chequeNumber"] = candidate.Reference;
                parameters["counterparty"] = candidate.SecondaryReference ?? string.Empty;
                parameters["direction"] = candidate.Direction ?? Cheque.DirectionIssued;
                break;
        }

        return parameters;
    }

    private static string PermissionFor(string alertType) => alertType switch
    {
        CashAlertTypes.ReceivableOverdue => CashPermissions.ReceivableView,
        CashAlertTypes.PayableDue => CashPermissions.PayableView,
        CashAlertTypes.ChequeDue => CashPermissions.ChequeView,
        _ => throw new ArgumentOutOfRangeException(nameof(alertType), alertType, "Unknown Cash alert type.")
    };

    private static string TemplateFor(string alertType) => alertType switch
    {
        CashAlertTypes.ReceivableOverdue => TemplateReceivableOverdue,
        CashAlertTypes.PayableDue => TemplatePayableDue,
        CashAlertTypes.ChequeDue => TemplateChequeDue,
        _ => throw new ArgumentOutOfRangeException(nameof(alertType), alertType, "Unknown Cash alert type.")
    };

    private static string EntityTypeFor(string alertType) => alertType switch
    {
        CashAlertTypes.ReceivableOverdue => "receivable",
        CashAlertTypes.PayableDue => "payable",
        CashAlertTypes.ChequeDue => "cheque",
        _ => throw new ArgumentOutOfRangeException(nameof(alertType), alertType, "Unknown Cash alert type.")
    };

    private static string LinkFor(string alertType) => alertType switch
    {
        CashAlertTypes.ReceivableOverdue => "/cash/receivables",
        CashAlertTypes.PayableDue => "/cash/payables",
        CashAlertTypes.ChequeDue => "/cash/cheques",
        _ => throw new ArgumentOutOfRangeException(nameof(alertType), alertType, "Unknown Cash alert type.")
    };

    private static string PriorityFor(CashAlertCandidate candidate) => candidate.AlertType switch
    {
        CashAlertTypes.ReceivableOverdue => "high",
        _ => candidate.DaysDelta < 0 ? "high" : "normal"
    };
}
