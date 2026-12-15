using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

internal sealed class ScheduleBaselinedConsumer(
    IProcessedEventStore eventStore, ITenantSetter tenantSetter, IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<ScheduleBaselinedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "cost.earned_value.schedule_baselined";
    public override string ModuleCode => "cost";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ScheduleBaselinedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken)
    {
        var e = envelope.Payload;
        return PlannedCurveWriter.ReplaceAsync(scopeFactory, context, envelope.TenantId, envelope.ProjectId,
            e.BaselineId, e.Version, e.CurvesInline, e.WorkPackages, cancellationToken);
    }
}

internal sealed class ScheduleRevisedConsumer(
    IProcessedEventStore eventStore, ITenantSetter tenantSetter, IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<ScheduleRevisedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "cost.earned_value.schedule_revised";
    public override string ModuleCode => "cost";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ScheduleRevisedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken)
    {
        var e = envelope.Payload;
        return PlannedCurveWriter.ReplaceAsync(scopeFactory, context, envelope.TenantId, envelope.ProjectId,
            e.BaselineId, e.Version, e.CurvesInline, e.WorkPackages, cancellationToken);
    }
}

/// <summary>Replaces the current curve of a project inside the consumer's transaction.</summary>
internal static class PlannedCurveWriter
{
    public static async Task ReplaceAsync(
        IServiceScopeFactory scopeFactory, IConsumerTransactionContext context, Guid tenantId, Guid? projectId,
        Guid baselineId, int version, bool curvesInline, IReadOnlyList<BaselineWorkPackageV1> workPackages,
        CancellationToken cancellationToken)
    {
        if (projectId is not Guid project || project == Guid.Empty)
            throw new InvalidOperationException($"Baseline '{baselineId}' was published without a project id.");
        if (context.DbConnection is null || context.DbTransaction is null)
            throw new InvalidOperationException("The planned curve consumer requires an ADO.NET transaction.");

        await using (var setTenant = context.DbConnection.CreateCommand())
        {
            setTenant.Transaction = context.DbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var parameter = setTenant.CreateParameter();
            parameter.ParameterName = "tenantId";
            parameter.Value = tenantId.ToString();
            setTenant.Parameters.Add(parameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(new TenantId(tenantId));

        var points = curvesInline
            ? workPackages.SelectMany(wp => wp.Points.Select(p => (wp.WorkPackageId, p.Date, Pct: p.PlannedPct))).ToList()
            : await ReadFromPlanningAsync(scope.ServiceProvider, baselineId, cancellationToken).ConfigureAwait(false);

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var current = await db.PlannedCurvePoints.Where(x => x.ProjectId == project && x.IsCurrent)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        // A late delivery of an older baseline is kept, but never replaces a newer one.
        var isNewest = current.Count == 0 || current[0].BaselineVersion < version;
        if (isNewest)
            current.ForEach(x => x.Retire());

        db.PlannedCurvePoints.AddRange(points.Select(p => WpPlannedCurvePoint.Create(
            Ids.New(), new TenantId(tenantId), project, p.WorkPackageId, baselineId, version, p.Date, p.Pct, isNewest)));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<(Guid WorkPackageId, DateOnly Date, decimal Pct)>> ReadFromPlanningAsync(
        IServiceProvider services, Guid baselineId, CancellationToken cancellationToken)
    {
        var curve = await services.GetRequiredService<IPlannedProgressQuery>()
            .GetCurveAsync(baselineId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Planning has no curve for baseline '{baselineId}'.");
        return [.. curve.Points.Where(x => x.WorkPackageId is not null)
            .Select(x => (x.WorkPackageId!.Value, x.Date, x.PlannedPct))];
    }
}
