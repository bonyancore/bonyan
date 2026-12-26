using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Domain.Approvals;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Approvals;

/// <summary>
/// PLT-216a: multi-step approvals against real PostgreSQL as the application role (<c>app</c>,
/// NOSUPERUSER NOBYPASSRLS) with the <c>app.tenant_id</c> GUC. Covers any/all/n_of rules,
/// limit_amount routing, duplicate votes, self-approval block and cross-tenant isolation.
/// </summary>
[Collection("PostgresApprovalTests")]
public sealed class LivePostgreSqlMultiStepApprovalTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";
    private const string RecordType = "purchase_order";
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private string _adminConnectionString = default!;
    private string _appConnectionString = default!;
    private readonly string _databaseName = "appr216a_" + Guid.NewGuid().ToString("N")[^8..];

    public async Task InitializeAsync()
    {
        var custom = Environment.GetEnvironmentVariable("BONYAN_TEST_PG_ADMIN_CONN")
            ?? Environment.GetEnvironmentVariable("COST_PG_ADMIN");
        var server = string.IsNullOrWhiteSpace(custom)
            ? "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev"
            : custom;

        var maintenanceBuilder = new NpgsqlConnectionStringBuilder(server) { Database = "postgres" };
        await using (var maintenance = new NpgsqlConnection(maintenanceBuilder.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using (var role = maintenance.CreateCommand())
            {
                role.CommandText = """
                    DO $$
                    BEGIN
                        IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                            CREATE ROLE app LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                        ELSE
                            ALTER ROLE app WITH LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                        END IF;
                    END $$;
                    """;
                await role.ExecuteNonQueryAsync();
            }

            await using (var create = maintenance.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE {_databaseName};";
                await create.ExecuteNonQueryAsync();
            }

            await using (var grant = maintenance.CreateCommand())
            {
                grant.CommandText = $"GRANT CONNECT ON DATABASE {_databaseName} TO app;";
                await grant.ExecuteNonQueryAsync();
            }

            NpgsqlConnection.ClearPool(maintenance);
        }

        _adminConnectionString = new NpgsqlConnectionStringBuilder(server)
        {
            Database = _databaseName
        }.ConnectionString;

        await using (var bootstrap = new NpgsqlConnection(_adminConnectionString))
        {
            await bootstrap.OpenAsync();
            await using var prepare = bootstrap.CreateCommand();
            prepare.CommandText = "CREATE EXTENSION IF NOT EXISTS citext;";
            await prepare.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                _adminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var db = new PlatformDbContext(options, new SettableTenantContext()))
        {
            await db.Database.MigrateAsync();
        }

        // Least privilege for the application role: DML on the approval chain and outbox tables;
        // approval_decisions stays SELECT + INSERT only (append-only).
        await using (var grants = new NpgsqlConnection(_adminConnectionString))
        {
            await grants.OpenAsync();
            await using var command = grants.CreateCommand();
            command.CommandText = """
                GRANT USAGE ON SCHEMA platform TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_policies TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_policy_steps TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_instances TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_steps TO app;
                GRANT SELECT, INSERT ON platform.approval_decisions TO app;
                GRANT SELECT, INSERT ON platform.outbox TO app;
                """;
            await command.ExecuteNonQueryAsync();
        }

        _appConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Username = "app",
            Password = AppPassword
        }.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        var admin = new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var drop = connection.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS {_databaseName} WITH (FORCE);";
        await drop.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Any_rule_completes_on_the_first_approval()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-any",
            new CreateApprovalStepRequest("user", [approver], null, ApprovalRuleModes.Any)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));
        Assert.Equal("pending", requested.Value.Status);
        Assert.Equal(1, requested.Value.CurrentStep);
        Assert.Equal([approver], requested.Value.ApproverIds);

        var decided = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, approver);
        Assert.True(decided.IsSuccess, Describe(decided));
        Assert.Equal("approved", decided.Value.Status);
        Assert.Equal("approved", decided.Value.ActiveStepStatus);

        var decisions = await service.ListDecisionsAsync(requested.Value.Id);
        var decision = Assert.Single(decisions);
        Assert.Equal(approver, decision.ActorId);
        Assert.Equal("approve", decision.Action);
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalRequestedEventV1.EventTypeName));
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.ApprovedEventType));
        Assert.Equal(0, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.RejectedEventType));
    }

    [Fact]
    public async Task All_rule_requires_every_approver_before_it_advances()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-all",
            new CreateApprovalStepRequest("user", [first, second], null, ApprovalRuleModes.All)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var firstVote = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, first);
        Assert.True(firstVote.IsSuccess, Describe(firstVote));
        Assert.Equal("pending", firstVote.Value.Status);
        Assert.Equal("pending", firstVote.Value.ActiveStepStatus);
        Assert.Equal(requested.Value.RowVersion + 1, firstVote.Value.RowVersion);

        var secondVote = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, second);
        Assert.True(secondVote.IsSuccess, Describe(secondVote));
        Assert.Equal("approved", secondVote.Value.Status);
        Assert.Equal("approved", secondVote.Value.ActiveStepStatus);
        Assert.Equal(2, (await service.ListDecisionsAsync(requested.Value.Id)).Count);
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.ApprovedEventType));
    }

    [Fact]
    public async Task NOf_rule_requires_n_distinct_approvals()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var third = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-nof",
            new CreateApprovalStepRequest("user", [first, second, third], null, ApprovalRuleModes.NOf, 2)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var firstVote = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, first);
        Assert.True(firstVote.IsSuccess, Describe(firstVote));
        Assert.Equal("pending", firstVote.Value.Status);

        var secondVote = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, second);
        Assert.True(secondVote.IsSuccess, Describe(secondVote));
        Assert.Equal("approved", secondVote.Value.Status);

        var decisions = await service.ListDecisionsAsync(requested.Value.Id);
        Assert.Equal(2, decisions.Count);
        Assert.Equal(
            new[] { first, second }.OrderBy(id => id),
            decisions.Select(decision => decision.ActorId).OrderBy(id => id));
        Assert.DoesNotContain(decisions, decision => decision.ActorId == third);
    }

    [Fact]
    public async Task Duplicate_vote_is_rejected_and_does_not_count_twice()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var third = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-dup",
            new CreateApprovalStepRequest("user", [first, second, third], null, ApprovalRuleModes.NOf, 2)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var firstVote = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, first);
        Assert.True(firstVote.IsSuccess, Describe(firstVote));

        var duplicate = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, first);
        Assert.False(duplicate.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalDuplicateVote, duplicate.Error.Code);
        Assert.Equal("pending", (await service.GetAsync(requested.Value.Id))!.Status);

        var decisionsAfterDuplicate = await service.ListDecisionsAsync(requested.Value.Id);
        Assert.Single(decisionsAfterDuplicate);

        var secondVote = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, second);
        Assert.True(secondVote.IsSuccess, Describe(secondVote));
        Assert.Equal("approved", secondVote.Value.Status);
        Assert.Equal(2, (await service.ListDecisionsAsync(requested.Value.Id)).Count);
    }

    [Fact]
    public async Task LimitAmount_routes_higher_amounts_through_more_steps()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var allOne = Guid.CreateVersion7();
        var allTwo = Guid.CreateVersion7();
        var nofOne = Guid.CreateVersion7();
        var nofTwo = Guid.CreateVersion7();
        var nofThree = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-routed",
            new CreateApprovalStepRequest("user", [first], null, ApprovalRuleModes.Any),
            new CreateApprovalStepRequest("user", [allOne, allTwo], 1_000m, ApprovalRuleModes.All),
            new CreateApprovalStepRequest("user", [nofOne, nofTwo, nofThree], 5_000m, ApprovalRuleModes.NOf, 2)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var listed = await service.ListPoliciesAsync();
        var stored = Assert.Single(listed);
        Assert.Equal([1, 2, 3], stored.Steps.Select(step => step.Order));
        Assert.Equal([ApprovalRuleModes.Any, ApprovalRuleModes.All, ApprovalRuleModes.NOf],
            stored.Steps.Select(step => step.RuleMode));
        Assert.Equal(2, stored.Steps[2].NOf);

        var low = await service.RequestAsync(
            new CreateApprovalRequestRequest(RecordType, Guid.CreateVersion7(), null, 999m, "EGP", null, null, null),
            requester);
        Assert.True(low.IsSuccess, Describe(low));
        Assert.Equal(1, await CountStepsAsync(low.Value.Id));

        var middle = await service.RequestAsync(
            new CreateApprovalRequestRequest(RecordType, Guid.CreateVersion7(), null, 1_000m, "EGP", null, null, null),
            requester);
        Assert.True(middle.IsSuccess, Describe(middle));
        Assert.Equal(2, await CountStepsAsync(middle.Value.Id));

        var afterMiddleStepTwo = await service.DecideAsync(
            middle.Value.Id, true, null, middle.Value.RowVersion, first);
        Assert.True(afterMiddleStepTwo.IsSuccess, Describe(afterMiddleStepTwo));
        Assert.Equal(2, afterMiddleStepTwo.Value.CurrentStep);
        Assert.Equal([allOne, allTwo], afterMiddleStepTwo.Value.ApproverIds);
        Assert.Equal(2, await CountOutboxAsync(middle.Value.Id, ApprovalRequestedEventV1.EventTypeName));
        Assert.Equal(0, await CountOutboxAsync(middle.Value.Id, ApprovalOutcomeEvent.ApprovedEventType));

        var middleAllOne = await service.DecideAsync(
            middle.Value.Id, true, null, afterMiddleStepTwo.Value.RowVersion, allOne);
        Assert.True(middleAllOne.IsSuccess, Describe(middleAllOne));
        Assert.Equal("pending", middleAllOne.Value.Status);

        var middleAllTwo = await service.DecideAsync(
            middle.Value.Id, true, null, middleAllOne.Value.RowVersion, allTwo);
        Assert.True(middleAllTwo.IsSuccess, Describe(middleAllTwo));
        Assert.Equal("approved", middleAllTwo.Value.Status);
        Assert.Equal(2, await CountOutboxAsync(middle.Value.Id, ApprovalRequestedEventV1.EventTypeName));
        Assert.Equal(1, await CountOutboxAsync(middle.Value.Id, ApprovalOutcomeEvent.ApprovedEventType));

        var high = await service.RequestAsync(
            new CreateApprovalRequestRequest(RecordType, Guid.CreateVersion7(), null, 5_000m, "EGP", null, null, null),
            requester);
        Assert.True(high.IsSuccess, Describe(high));
        Assert.Equal(3, await CountStepsAsync(high.Value.Id));

        var step1 = await service.DecideAsync(high.Value.Id, true, null, high.Value.RowVersion, first);
        Assert.True(step1.IsSuccess, Describe(step1));
        Assert.Equal(2, step1.Value.CurrentStep);

        var step2a = await service.DecideAsync(high.Value.Id, true, null, step1.Value.RowVersion, allOne);
        Assert.True(step2a.IsSuccess, Describe(step2a));
        var step2b = await service.DecideAsync(high.Value.Id, true, null, step2a.Value.RowVersion, allTwo);
        Assert.True(step2b.IsSuccess, Describe(step2b));
        Assert.Equal(3, step2b.Value.CurrentStep);
        Assert.Equal([nofOne, nofTwo, nofThree], step2b.Value.ApproverIds);
        Assert.Equal(3, await CountOutboxAsync(high.Value.Id, ApprovalRequestedEventV1.EventTypeName));

        var step3a = await service.DecideAsync(high.Value.Id, true, null, step2b.Value.RowVersion, nofOne);
        Assert.True(step3a.IsSuccess, Describe(step3a));
        Assert.Equal("pending", step3a.Value.Status);

        var step3b = await service.DecideAsync(high.Value.Id, true, null, step3a.Value.RowVersion, nofTwo);
        Assert.True(step3b.IsSuccess, Describe(step3b));
        Assert.Equal("approved", step3b.Value.Status);
        Assert.Equal(5, (await service.ListDecisionsAsync(high.Value.Id)).Count);
        Assert.Equal(3, await CountOutboxAsync(high.Value.Id, ApprovalRequestedEventV1.EventTypeName));
        Assert.Equal(1, await CountOutboxAsync(high.Value.Id, ApprovalOutcomeEvent.ApprovedEventType));
    }

    [Fact]
    public async Task Self_approval_is_blocked_with_explicit_error_code()
    {
        var onlyTenant = Guid.CreateVersion7();
        var service = CreateService(onlyTenant);
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();

        var onlyRequester = await service.CreatePolicyAsync(Policy(
            "po-self-only",
            new CreateApprovalStepRequest("user", [requester], null)));
        Assert.True(onlyRequester.IsSuccess, Describe(onlyRequester));

        var rejectedRequest = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.False(rejectedRequest.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalSelfApprovalDenied, rejectedRequest.Error.Code);

        var mixedTenant = Guid.CreateVersion7();
        service = CreateService(mixedTenant);
        var policy = await service.CreatePolicyAsync(Policy(
            "po-self-mixed",
            new CreateApprovalStepRequest("user", [requester, approver], null)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));
        Assert.Equal([approver], requested.Value.ApproverIds);

        var selfDecision = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, requester);
        Assert.False(selfDecision.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalSelfApprovalDenied, selfDecision.Error.Code);
        Assert.Equal(ErrorType.Forbidden, selfDecision.Error.Type);
        Assert.Equal(
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalSelfApprovalDenied),
            selfDecision.Error.Message);
        Assert.NotEqual(
            PlatformErrorCodes.Arabic(PlatformErrorCodes.ApprovalSelfApprovalDenied),
            selfDecision.Error.Message);

        Assert.Equal("pending", (await service.GetAsync(requested.Value.Id))!.Status);
        Assert.Empty(await service.ListDecisionsAsync(requested.Value.Id));
    }

    [Fact]
    public async Task Cross_tenant_isolation_hides_policies_instances_steps_and_decisions()
    {
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var requesterA = Guid.CreateVersion7();
        var approverA = Guid.CreateVersion7();
        var requesterB = Guid.CreateVersion7();
        var approverB = Guid.CreateVersion7();
        var serviceA = CreateService(tenantA);
        var serviceB = CreateService(tenantB);

        var policyA = await serviceA.CreatePolicyAsync(Policy(
            "shared-code",
            new CreateApprovalStepRequest("user", [approverA], null, ApprovalRuleModes.Any)));
        Assert.True(policyA.IsSuccess, Describe(policyA));
        var policyB = await serviceB.CreatePolicyAsync(Policy(
            "shared-code",
            new CreateApprovalStepRequest("user", [approverB], null, ApprovalRuleModes.Any)));
        Assert.True(policyB.IsSuccess, Describe(policyB));
        Assert.NotEqual(policyA.Value.Id, policyB.Value.Id);

        var requestA = await serviceA.RequestAsync(Request(requesterA, 500m), requesterA);
        Assert.True(requestA.IsSuccess, Describe(requestA));
        var requestB = await serviceB.RequestAsync(Request(requesterB, 500m), requesterB);
        Assert.True(requestB.IsSuccess, Describe(requestB));

        Assert.Null(await serviceB.GetAsync(requestA.Value.Id));
        Assert.Empty(await serviceB.ListDecisionsAsync(requestA.Value.Id));

        var crossDecision = await serviceB.DecideAsync(
            requestA.Value.Id, true, null, requestA.Value.RowVersion, approverB);
        Assert.False(crossDecision.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalNotFound, crossDecision.Error.Code);

        var policiesB = await serviceB.ListPoliciesAsync();
        var onlyPolicyB = Assert.Single(policiesB);
        Assert.Equal(policyB.Value.Id, onlyPolicyB.Id);
        Assert.Equal([approverB], onlyPolicyB.Steps[0].ApproverIds);

        await using (var appConnection = new NpgsqlConnection(_appConnectionString))
        {
            await appConnection.OpenAsync();
            await SetSessionTenantAsync(appConnection, tenantB);
            Assert.Equal(0L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_policies WHERE id = @id;", policyA.Value.Id));
            Assert.Equal(0L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_instances WHERE id = @id;", requestA.Value.Id));
            Assert.Equal(0L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_steps WHERE instance_id = @id;", requestA.Value.Id));
            Assert.Equal(0L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_decisions WHERE instance_id = @id;", requestA.Value.Id));

            await SetSessionTenantAsync(appConnection, tenantA);
            Assert.Equal(1L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_policies WHERE id = @id;", policyA.Value.Id));
            Assert.Equal(1L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_instances WHERE id = @id;", requestA.Value.Id));
            Assert.Equal(1L, await ScalarAsync(appConnection,
                "SELECT count(*) FROM platform.approval_steps WHERE instance_id = @id;", requestA.Value.Id));
        }

        var approveA = await serviceA.DecideAsync(
            requestA.Value.Id, true, null, requestA.Value.RowVersion, approverA);
        Assert.True(approveA.IsSuccess, Describe(approveA));
        Assert.Equal("approved", approveA.Value.Status);
    }

    private PostgresApprovalService CreateService(Guid tenantId)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnectionString
            })
            .Build();

        return new PostgresApprovalService(
            configuration,
            new FixedTenantContext(tenantId),
            new EmptyApproverDirectory(),
            new FixedTimeProvider(FixedNow));
    }

    private static CreateApprovalPolicyRequest Policy(
        string code, params CreateApprovalStepRequest[] steps) =>
        PolicyAtPriority(code, 10, steps);

    private static CreateApprovalPolicyRequest PolicyAtPriority(
        string code, int priority, params CreateApprovalStepRequest[] steps) =>
        new(
            code,
            RecordType,
            0m,
            null,
            "EGP",
            null,
            null,
            priority,
            new DateOnly(2020, 1, 1),
            null,
            steps);

    private static CreateApprovalRequestRequest Request(Guid requester, decimal amount) =>
        new(RecordType, Guid.CreateVersion7(), null, amount, "EGP", null, null, null);

    private async Task<int> CountStepsAsync(Guid instanceId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.approval_steps WHERE instance_id = @id;";
        command.Parameters.AddWithValue("id", instanceId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CountOutboxAsync(Guid aggregateId, string eventType)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*) FROM platform.outbox
            WHERE aggregate_id = @id AND type = @type;
            """;
        command.Parameters.AddWithValue("id", aggregateId);
        command.Parameters.AddWithValue("type", eventType);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task SetSessionTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
        command.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Describe<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private sealed class FixedTenantContext : ITenantContext, ITenantSetter
    {
        public FixedTenantContext(Guid tenantId) => Current = TenantId.From(tenantId);

        public bool HasTenant => true;

        public TenantId Current { get; private set; }

        public void SetTenant(TenantId tenantId) => Current = tenantId;

        public IDisposable BeginScope(TenantId tenantId) => throw new NotSupportedException();
    }

    private sealed class EmptyApproverDirectory : IApproverDirectory
    {
        public Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(
            ApprovalResolutionRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverCandidate>>([]);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
