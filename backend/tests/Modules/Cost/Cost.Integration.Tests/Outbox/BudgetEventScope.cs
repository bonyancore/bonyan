using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Outbox;

/// <summary>
/// A live PostgreSQL scope wired exactly like the host: the real Core, Platform and Cost
/// registrations, so the approval consumer, the outbox writer and the number series are the
/// production implementations (no fake is registered).
/// </summary>
internal sealed class BudgetEventScope : IAsyncDisposable
{
    /// <summary>The ticket's maximum budget size; the payload-size test uses it.</summary>
    public const int LargeLineCount = 5000;

    private static readonly List<int> RecordedPayloadSizes = [];

    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;
    private readonly CostPostgresFixture _fixture;

    private BudgetEventScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        CostPostgresFixture fixture,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId)
    {
        _provider = provider;
        _scope = scope;
        _fixture = fixture;
        Tenant = tenant;
        ProjectId = projectId;
        WorkPackageId = workPackageId;
        CostCodeId = costCodeId;
    }

    public TenantId Tenant { get; }

    public Guid ProjectId { get; }

    public Guid WorkPackageId { get; }

    public Guid CostCodeId { get; }

    public IBudgetService Service => _scope.ServiceProvider.GetRequiredService<IBudgetService>();

    public IEventHandler<ApprovalOutcomeEvent> Events =>
        _scope.ServiceProvider.GetRequiredService<IEventHandler<ApprovalOutcomeEvent>>();

    public IApprovalService Approvals =>
        _scope.ServiceProvider.GetRequiredService<IApprovalService>();

    /// <summary>The sizes measured by the payload test, so the report can quote a real number.</summary>
    public static IReadOnlyList<int> PayloadSizes => RecordedPayloadSizes;

    public static void RecordPayloadSize(int size) => RecordedPayloadSizes.Add(size);

    public static async Task<BudgetEventScope> OpenAsync(CostPostgresFixture fixture, TenantId? tenant = null)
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

        return new BudgetEventScope(
            provider, scope, resolvedTenant, fixture,
            references.ProjectId, references.WorkPackageId, references.CostCodeId);
    }

    /// <summary>Creates a draft with one line and submits it, returning the submitted budget.</summary>
    public async Task<BudgetDto> SubmitAsync()
    {
        var created = await Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(WorkPackageId, CostCodeId, 100m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        await ProvisionBudgetPolicyAsync();

        var submitted = await Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);
        Assert.True(submitted.IsSuccess, Describe(submitted));

        return submitted.Value;
    }

    /// <summary>Submits a budget carrying <paramref name="lineCount"/> distinct lines.</summary>
    public async Task<BudgetDto> SubmitWithLinesAsync(int lineCount)
    {
        // 100 work packages × 50 cost codes gives 5,000 distinct pairs, so every line satisfies the
        // (work package, cost code) uniqueness rule and the reference gate at the same time.
        var bulk = await _fixture.SeedBulkReferencesAsync(Tenant, workPackageCount: 100, costCodeCount: 50);

        var created = await Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(bulk.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var inputs = Enumerable.Range(0, lineCount)
            .Select(index => new BudgetLineInput(
                bulk.WorkPackageIds[index % bulk.WorkPackageIds.Count],
                bulk.CostCodeIds[index / bulk.WorkPackageIds.Count % bulk.CostCodeIds.Count],
                10m, 0m, 0m, 0m, 0m))
            .ToList();

        var lines = await Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null, new BulkBudgetLinesRequest(inputs));
        Assert.True(lines.IsSuccess, Describe(lines));

        await ProvisionBudgetPolicyAsync();

        var submitted = await Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);
        Assert.True(submitted.IsSuccess, Describe(submitted));

        return submitted.Value;
    }

    /// <summary>Creates version n+1 from an approved budget and submits it.</summary>
    public async Task<BudgetDto> CreateAndSubmitVersionAsync(Guid sourceBudgetId)
    {
        var created = await Service.CreateVersionAsync(
            Guid.CreateVersion7(),
            sourceBudgetId,
            new CreateBudgetRequest(ProjectId, ChangeReason: "scope change"));
        Assert.True(created.IsSuccess, Describe(created));

        var submitted = await Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);
        Assert.True(submitted.IsSuccess, Describe(submitted));

        return submitted.Value;
    }

    public Task ApproveAsync(BudgetDto submitted) => HandleAsync(submitted, "approved", null);

    public Task RejectAsync(BudgetDto submitted, string reason) => HandleAsync(submitted, "rejected", reason);

    public async Task CancelAsync(Guid budgetId)
    {
        var cancelled = await Service.CancelAsync(budgetId, null);
        Assert.True(cancelled.IsSuccess, Describe(cancelled));
    }

    /// <summary>
    /// Publishes the approval outcome inside a transaction that is then rolled back, proving the
    /// outbox row is not committed on its own.
    /// </summary>
    public async Task PublishThenRollbackAsync(Guid budgetId)
    {
        var db = _scope.ServiceProvider.GetRequiredService<CostDbContext>();
        var budget = await db.Budgets.Include(b => b.Lines)
            .SingleAsync(b => b.Id == budgetId);

        budget.MarkApproved(Guid.CreateVersion7(), DateTimeOffset.UtcNow);

        var publisher = new Construction.Cost.Infrastructure.Outbox.BudgetEventPublisher(
            db,
            _scope.ServiceProvider.GetRequiredService<ITenantContext>(),
            _scope.ServiceProvider.GetRequiredService<IClock>());

        await using var transaction = await db.Database.BeginTransactionAsync();
        publisher.PublishApproved(budget, causationId: null);
        await db.SaveChangesAsync();
        await transaction.RollbackAsync();
    }

    public async Task<string> ReadStatusAsync(Guid budgetId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status FROM cost.budgets WHERE id = @id;";
        command.Parameters.AddWithValue("id", budgetId);

        return (string)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException($"Budget '{budgetId}' was not found."));
    }

    public async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(Guid aggregateId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        // platform.outbox is under forced RLS, so the reading session must carry the tenant GUC or
        // the policy sees an empty setting and the query fails on the uuid cast.
        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, type, aggregate_id, aggregate_version, payload, occurred_at,
                   attempts, next_attempt_at, dispatched_at, dead_at, project_id
            FROM platform.outbox
            WHERE aggregate_id = @aggregateId
            ORDER BY occurred_at, id;
            """;
        command.Parameters.AddWithValue("aggregateId", aggregateId);

        var rows = new List<OutboxRow>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new OutboxRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.GetGuid(3),
                reader.GetInt64(4),
                reader.GetString(5),
                reader.GetFieldValue<DateTimeOffset>(6),
                reader.GetInt32(7),
                reader.GetFieldValue<DateTimeOffset>(8),
                reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9),
                reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10),
                reader.IsDBNull(11) ? null : reader.GetGuid(11)));
        }

        return rows;
    }

    /// <summary>Simulates one failed dispatch attempt, as the real dispatcher would record it.</summary>
    public async Task MarkDeliveryFailedAsync(Guid messageId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE platform.outbox
            SET attempts = attempts + 1,
                next_attempt_at = now() + interval '10 seconds',
                locked_by = NULL,
                locked_until = NULL
            WHERE id = @id;
            """;
        command.Parameters.AddWithValue("id", messageId);

        await command.ExecuteNonQueryAsync();
    }

    public async Task MarkDispatchedAsync(Guid messageId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE platform.outbox SET dispatched_at = now() WHERE id = @id;";
        command.Parameters.AddWithValue("id", messageId);

        await command.ExecuteNonQueryAsync();
    }

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root.");
    }

    public ValueTask DisposeAsync() => new(DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }

    private Task HandleAsync(BudgetDto submitted, string status, string? comment)
    {
        Assert.NotNull(submitted.TotalAmount);
        var outcome = new ApprovalOutcomeEvent(
            submitted.ApprovalInstanceId!.Value,
            ICostBudgetPlatformGateway.RecordType,
            submitted.Id,
            status,
            submitted.TotalAmount.Value,
            submitted.Currency,
            comment);

        var envelope = new EventEnvelope<ApprovalOutcomeEvent>(
            Guid.CreateVersion7(),
            status == "approved"
                ? ApprovalOutcomeEvent.ApprovedEventType
                : ApprovalOutcomeEvent.RejectedEventType,
            DateTimeOffset.UtcNow,
            Tenant.Value,
            null,
            null,
            Guid.Empty,
            null,
            outcome);

        return Events.HandleAsync(envelope);
    }

    private async Task ProvisionBudgetPolicyAsync()
    {
        var policy = await Approvals.CreatePolicyAsync(new CreateApprovalPolicyRequest(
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

    private static string Describe<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }
}
