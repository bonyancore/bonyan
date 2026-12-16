using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Reporting.Contracts;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Reporting.Infrastructure.Jobs;

/// <summary>
/// Spec 03 §9 (<c>ExceptionDailyEvaluation</c>): runs daily at 05:00 in the tenant's timezone and
/// reconciles exceptions across all non-closed, non-cancelled projects of the tenant.
/// </summary>
public sealed class ExceptionEvaluationJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "reporting_exception_evaluation";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.EntitlementCode;

    public string JobName => Name;

    public string Queue => JobQueues.Reports;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => "0 5 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<ReportingDbContext>();
        var engine = scope.ServiceProvider.GetRequiredService<IExceptionEngine>();
        var asOf = TenantToday(context.Clock.UtcNow, context.TimeZoneId);

        var projectIds = await db.Projects
            .AsNoTracking()
            .Where(x => x.Status == null || (x.Status != "closed" && x.Status != "cancelled"))
            .Select(x => x.ProjectId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var projectId in projectIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await engine.EvaluateProjectAsync(projectId, asOf, cancellationToken).ConfigureAwait(false);
        }
    }

    private static DateOnly TenantToday(DateTimeOffset utcNow, string? timeZoneId)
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
