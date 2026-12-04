using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Core.Infrastructure;
using Construction.Cost.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Persistence;

/// <summary>
/// I11–I14: approval outcomes reach the budget through the real idempotent consumer
/// (<c>platform.processed_events</c> + the Cost transaction), including duplicate delivery, a foreign
/// record type and the supersede chain when a newer version is approved.
/// </summary>
public sealed class ApprovalOutcomeTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task Approved_MakesTheBudgetCurrent()
    {
        await using var scope = await OpenAsync();
        var submitted = await SubmitAsync(scope, newProject: true);

        var reread = await ReadAsync(scope.Tenant, submitted.Id);
        Assert.Equal(submitted.ApprovalInstanceId, reread.Value.ApprovalInstanceId);
        Assert.Equal("submitted", reread.Value.Status);

        await HandleAsync(scope, submitted, "approved", comment: null);

        var budget = await ReadAsync(scope.Tenant, submitted.Id);
        Assert.True(budget.IsSuccess, Describe(budget));
        Assert.Equal("approved", budget.Value.Status);
        Assert.True(budget.Value.IsCurrent);
    }

    [DockerFact]
    public async Task DuplicateDelivery_ChangesNothingAndIsRecordedOnce()
    {
        await using var scope = await OpenAsync();
        var submitted = await SubmitAsync(scope, newProject: true);
        var envelope = BuildEnvelope(scope.Tenant, submitted, "approved", null);

        await scope.Events.HandleAsync(envelope);
        await scope.Events.HandleAsync(envelope);

        var budget = await ReadAsync(scope.Tenant, submitted.Id);
        Assert.True(budget.IsSuccess, Describe(budget));
        Assert.Equal("approved", budget.Value.Status);

        var processed = await scope.CountProcessedAsync(envelope.EventId);
        Assert.Equal(1L, processed);
    }

    [DockerFact]
    public async Task Rejected_IsTerminalWithTheReasonStored()
    {
        await using var scope = await OpenAsync();
        var submitted = await SubmitAsync(scope, newProject: true);

        await HandleAsync(scope, submitted, "rejected", comment: "over the capex threshold");

        var budget = await ReadAsync(scope.Tenant, submitted.Id);
        Assert.True(budget.IsSuccess, Describe(budget));
        Assert.Equal("rejected", budget.Value.Status);
        Assert.False(budget.Value.IsCurrent);

        await using var next = await OpenAsync(scope.Tenant);
        var cancelled = await next.Service.CancelAsync(submitted.Id, null);
        Assert.False(cancelled.IsSuccess);
        Assert.Equal(CostErrorCodes.InvalidStateTransition, cancelled.Error.Code);
    }

    [DockerFact]
    public async Task ApprovedSecondVersion_SupersedesTheFirst()
    {
        await using var scope = await OpenAsync();
        var first = await SubmitAsync(scope, newProject: true);
        await HandleAsync(scope, first, "approved", null);

        // A new request arrives after the approval committed, so it runs in its own scope.
        await using var second_scope = await OpenAsync(scope.Tenant);

        var second = await second_scope.Service.CreateVersionAsync(
            Guid.CreateVersion7(), first.Id,
            new CreateBudgetRequest(first.ProjectId, ChangeReason: "scope change"));
        Assert.True(second.IsSuccess, Describe(second));
        Assert.Equal(2, second.Value.Version);
        Assert.Equal(first.Id, second.Value.SupersedesId);

        var submitted = await second_scope.Service.SubmitAsync(
            second.Value.Id, Guid.CreateVersion7(), null);
        Assert.True(submitted.IsSuccess, Describe(submitted));

        await HandleAsync(scope, submitted.Value, "approved", null);

        var oldVersion = await ReadAsync(scope.Tenant, first.Id);
        var newVersion = await ReadAsync(scope.Tenant, second.Value.Id);

        Assert.True(oldVersion.IsSuccess && newVersion.IsSuccess);
        Assert.Equal("superseded", oldVersion.Value.Status);
        Assert.False(oldVersion.Value.IsCurrent);
        Assert.Equal("approved", newVersion.Value.Status);
        Assert.True(newVersion.Value.IsCurrent);
    }

    [DockerFact]
    public async Task OutcomeForAnotherRecordType_IsIgnored()
    {
        await using var scope = await OpenAsync();
        var submitted = await SubmitAsync(scope, newProject: true);

        var foreign = new ApprovalOutcomeEvent(
            submitted.ApprovalInstanceId!.Value,
            "purchase_request",
            submitted.Id,
            "approved",
            submitted.TotalAmount!.Value,
            submitted.TotalAmount,
            submitted.Currency);

        await scope.Events.HandleAsync(Envelope(scope.Tenant, foreign, "platform.approval.approved.v1"));

        var budget = await ReadAsync(scope.Tenant, submitted.Id);
        Assert.True(budget.IsSuccess, Describe(budget));
        Assert.Equal("submitted", budget.Value.Status);
    }

    private static ApprovalOutcomeEvent Outcome(BudgetDto submitted, string status, string? comment) =>
        new(submitted.ApprovalInstanceId!.Value, ICostBudgetPlatformGateway.RecordType, submitted.Id,
            status, submitted.TotalAmount!.Value, submitted.Currency, comment);
            status, submitted.TotalAmount, submitted.Currency, comment);

    private static EventEnvelope<ApprovalOutcomeEvent> Envelope(
        TenantId tenant, ApprovalOutcomeEvent payload, string type) =>
        new(Guid.CreateVersion7(), type, DateTimeOffset.UtcNow, tenant.Value, null, null, Guid.Empty, null, payload);

    private static EventEnvelope<ApprovalOutcomeEvent> BuildEnvelope(
        TenantId tenant, BudgetDto submitted, string status, string? comment) =>
        Envelope(
            tenant,
            Outcome(submitted, status, comment),
            status == "approved"
                ? ApprovalOutcomeEvent.ApprovedEventType
                : ApprovalOutcomeEvent.RejectedEventType);

    private static Task HandleAsync(
        BudgetScope scope, BudgetDto submitted, string status, string? comment) =>
        scope.Events.HandleAsync(BuildEnvelope(scope.Tenant, submitted, status, comment));

    private static async Task<BudgetDto> SubmitAsync(BudgetScope scope, bool newProject)
    {
        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
            Guid.CreateVersion7(), new CreateBudgetRequest(Guid.CreateVersion7()));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(scope.WorkPackageId, scope.CostCodeId, 100m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        await ProvisionBudgetPolicyAsync(scope);

        var submitted = await scope.Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);
        Assert.True(submitted.IsSuccess, Describe(submitted));
        _ = newProject;
        return submitted.Value;
    }

    private static async Task ProvisionBudgetPolicyAsync(BudgetScope scope)
    {
        var policy = await scope.Approvals.CreatePolicyAsync(new CreateApprovalPolicyRequest(
            Code: "budget-standard",
            RecordType: ICostBudgetPlatformGateway.RecordType,
            MinAmount: 0m,
            MaxAmount: null,
            Currency: "SAR",
            ProjectId: null,
            Trade: null,
            Priority: 10,
            EffectiveFrom: new DateOnly(2020, 1, 1),
            EffectiveTo: null,
            Steps: [new CreateApprovalStepRequest("user", [Guid.CreateVersion7()], null)]));

        Assert.True(policy.IsSuccess, $"policy: {policy.Error.Code} / {policy.Error.Message}");
    }

    private static string Describe<T>(Construction.Kernel.Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    /// <summary>Reads through a fresh scope, so no in-flight transaction snapshot hides the outcome.</summary>
    private async Task<Result<BudgetDto>> ReadAsync(TenantId tenant, Guid budgetId)
    {
        await using var fresh = await OpenAsync(tenant);
        return await fresh.Service.GetAsync(budgetId);
    }

    private async Task<BudgetScope> OpenAsync(TenantId? tenant = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(configuration);
        services.AddPlatformInfrastructure(configuration);
        services.AddCostInfrastructure(configuration);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var resolvedTenant = tenant ?? TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(resolvedTenant);
        var references = await fixture.SeedCoreReferencesAsync(resolvedTenant);

        return new BudgetScope(
            provider, scope, resolvedTenant, fixture, references.ProjectId, references.WorkPackageId, references.CostCodeId);
            provider, scope, resolvedTenant, fixture, references.WorkPackageId, references.CostCodeId);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class BudgetScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        CostPostgresFixture fixture,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId) : IAsyncDisposable
    {
        public Guid ProjectId { get; } = projectId;

        Guid workPackageId,
        Guid costCodeId) : IAsyncDisposable
    {
        public Guid WorkPackageId { get; } = workPackageId;

        public Guid CostCodeId { get; } = costCodeId;
        public TenantId Tenant { get; } = tenant;

        public IBudgetService Service { get; } =
            scope.ServiceProvider.GetRequiredService<IBudgetService>();

        public IEventHandler<ApprovalOutcomeEvent> Events { get; } =
            scope.ServiceProvider.GetRequiredService<IEventHandler<ApprovalOutcomeEvent>>();

        public IApprovalService Approvals { get; } =
            scope.ServiceProvider.GetRequiredService<IApprovalService>();

        public async Task<long> CountProcessedAsync(Guid eventId)
        {
            await using var connection = new Npgsql.NpgsqlConnection(fixture.AppBuilder().ConnectionString);
            await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT count(*) FROM platform.processed_events WHERE event_id = @id;";
            command.Parameters.AddWithValue("id", eventId);

            return Convert.ToInt64(
                await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
