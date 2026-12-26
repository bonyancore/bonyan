using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Tasks;
using Construction.Platform.Core.Domain.Approvals;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.Tasks;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Approvals;

/// <summary>
/// PLT-216b against real PostgreSQL as the application role (app, NOSUPERUSER NOBYPASSRLS):
/// delegations, return/reassign/cancel, previous-step task closure, escalation job idempotency,
/// full-chain simulation, and default policy seeding.
/// </summary>
[Collection("PostgresApprovalTests")]
public sealed class LivePostgreSqlApprovalDelegationActionsTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";
    private const string RecordType = "procurement.purchase_order";
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private string _adminConnectionString = default!;
    private string _appConnectionString = default!;
    private readonly string _databaseName = "appr216b_" + Guid.NewGuid().ToString("N")[^8..];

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

        await using (var db = new PlatformDbContext(options, new MutableTenantContext()))
        {
            await db.Database.MigrateAsync();
        }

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
                GRANT SELECT, INSERT, UPDATE ON platform.approval_delegations TO app;
                GRANT SELECT, INSERT ON platform.outbox TO app;
                GRANT SELECT, INSERT ON platform.audit_log TO app;
                GRANT SELECT ON platform.users TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.tasks TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.task_status_history TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.record_watchers TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.task_number_sequences TO app;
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
    public async Task Active_delegation_permits_delegate_but_self_approval_through_delegation_is_blocked()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var delegateUser = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-delegated",
            new CreateApprovalStepRequest("user", [approver], null, ApprovalRuleModes.Any)));
        Assert.True(policy.IsSuccess, Describe(policy));

        var delegation = await service.CreateDelegationAsync(
            approver,
            new CreateApprovalDelegationRequest(
                delegateUser, FixedNow.AddHours(-1), FixedNow.AddHours(2), "procurement"));
        Assert.True(delegation.IsSuccess, Describe(delegation));
        Assert.True(delegation.Value.IsActive);

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var approved = await service.DecideAsync(
            requested.Value.Id, true, "delegated approval", requested.Value.RowVersion, delegateUser);
        Assert.True(approved.IsSuccess, Describe(approved));
        Assert.Equal("approved", approved.Value.Status);

        var decisions = await service.ListDecisionsAsync(requested.Value.Id);
        var decision = Assert.Single(decisions);
        Assert.Equal(delegateUser, decision.ActorId);
        Assert.Equal("approve", decision.Action);
        Assert.Equal(1, await CountAuditActionAsync(tenantId, "approval.delegation_created"));

        // The original requester remains blocked even when an approver delegates to them.
        var selfTenant = Guid.CreateVersion7();
        var selfRequester = Guid.CreateVersion7();
        var selfApprover = Guid.CreateVersion7();
        var selfService = CreateService(selfTenant);
        Assert.True((await selfService.CreatePolicyAsync(Policy(
            "po-self-delegated",
            new CreateApprovalStepRequest("user", [selfApprover], null, ApprovalRuleModes.Any)))).IsSuccess);
        var selfDelegation = await selfService.CreateDelegationAsync(
            selfApprover,
            new CreateApprovalDelegationRequest(
                selfRequester, FixedNow.AddHours(-1), FixedNow.AddHours(2), "procurement"));
        Assert.True(selfDelegation.IsSuccess, Describe(selfDelegation));
        var selfRequest = await selfService.RequestAsync(Request(selfRequester, 500m), selfRequester);
        Assert.True(selfRequest.IsSuccess, Describe(selfRequest));

        var selfAttempt = await selfService.DecideAsync(
            selfRequest.Value.Id, true, null, selfRequest.Value.RowVersion, selfRequester);
        Assert.False(selfAttempt.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalSelfApprovalDenied, selfAttempt.Error.Code);
    }

    [Fact]
    public async Task Delegated_vote_scope_is_enforced_and_duplicate_votes_on_all_rule_are_rejected()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var delegateFirst = Guid.CreateVersion7();
        var delegateSecond = Guid.CreateVersion7();
        var wrongScopeDelegate = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-all-delegated",
            new CreateApprovalStepRequest("user", [first, second], null, ApprovalRuleModes.All)));
        Assert.True(policy.IsSuccess, Describe(policy));

        Assert.True((await service.CreateDelegationAsync(
            first, new CreateApprovalDelegationRequest(
                delegateFirst, FixedNow.AddHours(-1), FixedNow.AddHours(2), "procurement"))).IsSuccess);
        Assert.True((await service.CreateDelegationAsync(
            first, new CreateApprovalDelegationRequest(
                wrongScopeDelegate, FixedNow.AddHours(-1), FixedNow.AddHours(2), "contracts"))).IsSuccess);
        Assert.True((await service.CreateDelegationAsync(
            second, new CreateApprovalDelegationRequest(
                delegateSecond, FixedNow.AddHours(-1), FixedNow.AddHours(2), null))).IsSuccess);

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var wrongScope = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, wrongScopeDelegate);
        Assert.False(wrongScope.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalNotApprover, wrongScope.Error.Code);

        var firstVote = await service.DecideAsync(
            requested.Value.Id, true, null, requested.Value.RowVersion, delegateFirst);
        Assert.True(firstVote.IsSuccess, Describe(firstVote));
        Assert.Equal("pending", firstVote.Value.Status);

        var duplicate = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, delegateFirst);
        Assert.False(duplicate.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalDuplicateVote, duplicate.Error.Code);

        var secondVote = await service.DecideAsync(
            requested.Value.Id, true, null, firstVote.Value.RowVersion, delegateSecond);
        Assert.True(secondVote.IsSuccess, Describe(secondVote));
        Assert.Equal("approved", secondVote.Value.Status);
        Assert.Equal(2, (await service.ListDecisionsAsync(requested.Value.Id)).Count);
    }

    [Fact]
    public async Task Expired_future_and_revoked_delegations_are_rejected()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var expiredDelegate = Guid.CreateVersion7();
        var futureDelegate = Guid.CreateVersion7();
        var revokedDelegate = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        Assert.True((await service.CreatePolicyAsync(Policy(
            "po-delegation-window",
            new CreateApprovalStepRequest("user", [approver], null, ApprovalRuleModes.Any)))).IsSuccess);

        var expired = await service.CreateDelegationAsync(
            approver,
            new CreateApprovalDelegationRequest(
                expiredDelegate, FixedNow.AddDays(-2), FixedNow.AddHours(-1), "procurement"));
        Assert.True(expired.IsSuccess, Describe(expired));
        Assert.False(expired.Value.IsActive);

        var future = await service.CreateDelegationAsync(
            approver,
            new CreateApprovalDelegationRequest(
                futureDelegate, FixedNow.AddHours(1), null, "procurement"));
        Assert.True(future.IsSuccess, Describe(future));
        Assert.False(future.Value.IsActive);

        var active = await service.CreateDelegationAsync(
            approver,
            new CreateApprovalDelegationRequest(
                revokedDelegate, FixedNow.AddHours(-1), null, "procurement"));
        Assert.True(active.IsSuccess, Describe(active));
        Assert.True(active.Value.IsActive);
        var revoked = await service.RevokeDelegationAsync(active.Value.Id, approver);
        Assert.True(revoked.IsSuccess, Describe(revoked));
        Assert.False(revoked.Value.IsActive);
        Assert.NotNull(revoked.Value.RevokedAt);
        var revokedAgain = await service.RevokeDelegationAsync(active.Value.Id, approver);
        Assert.False(revokedAgain.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, revokedAgain.Error.Code);

        var listed = await service.ListDelegationsAsync(approver);
        Assert.Equal(3, listed.Count);
        Assert.All(listed, item => Assert.False(item.IsActive));

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        foreach (var actor in new[] { expiredDelegate, futureDelegate, revokedDelegate })
        {
            var attempt = await service.DecideAsync(
                requested.Value.Id, true, null, requested.Value.RowVersion, actor);
            Assert.False(attempt.IsSuccess);
            Assert.Equal(PlatformErrorCodes.ApprovalNotApprover, attempt.Error.Code);
        }

        Assert.Equal("pending", (await service.GetAsync(requested.Value.Id))!.Status);
    }

    [Fact]
    public async Task Delegation_table_enforces_cross_tenant_rls()
    {
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var delegatorA = Guid.CreateVersion7();
        var delegateA = Guid.CreateVersion7();
        var serviceA = CreateService(tenantA);
        var serviceB = CreateService(tenantB);

        var created = await serviceA.CreateDelegationAsync(
            delegatorA,
            new CreateApprovalDelegationRequest(delegateA, FixedNow.AddHours(-1), null, "procurement"));
        Assert.True(created.IsSuccess, Describe(created));

        Assert.Empty(await serviceB.ListDelegationsAsync(delegatorA));
        var crossRevoke = await serviceB.RevokeDelegationAsync(created.Value.Id, delegatorA);
        Assert.False(crossRevoke.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalDelegationNotFound, crossRevoke.Error.Code);

        await using (var connection = new NpgsqlConnection(_appConnectionString))
        {
            await connection.OpenAsync();
            await SetSessionTenantAsync(connection, tenantB);
            Assert.Equal(0L, await ScalarLongAsync(connection,
                "SELECT count(*) FROM platform.approval_delegations WHERE id = @id;", created.Value.Id));
            await SetSessionTenantAsync(connection, tenantA);
            Assert.Equal(1L, await ScalarLongAsync(connection,
                "SELECT count(*) FROM platform.approval_delegations WHERE id = @id;", created.Value.Id));
        }

        await using (var admin = new NpgsqlConnection(_adminConnectionString))
        {
            await admin.OpenAsync();
            await using var flags = admin.CreateCommand();
            flags.CommandText = """
                SELECT relrowsecurity, relforcerowsecurity
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'platform' AND c.relname = 'approval_delegations';
                """;
            await using var reader = await flags.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.True(reader.GetBoolean(0));
            Assert.True(reader.GetBoolean(1));
        }
    }

    [Fact]
    public async Task Return_action_requires_reason_audits_and_rejects_invalid_transition_with_bilingual_error()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        Assert.True((await service.CreatePolicyAsync(Policy(
            "po-return",
            new CreateApprovalStepRequest("user", [approver], null, ApprovalRuleModes.Any)))).IsSuccess);
        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var missingReason = await service.ReturnAsync(requested.Value.Id, " ", requested.Value.RowVersion, approver);
        Assert.False(missingReason.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalActionReasonRequired, missingReason.Error.Code);
        Assert.NotEqual(
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalActionReasonRequired),
            PlatformErrorCodes.Arabic(PlatformErrorCodes.ApprovalActionReasonRequired));

        var returned = await service.ReturnAsync(
            requested.Value.Id, "rework the quantity", requested.Value.RowVersion, approver);
        Assert.True(returned.IsSuccess, Describe(returned));
        Assert.Equal("returned", returned.Value.Status);
        Assert.Equal("returned", returned.Value.ActiveStepStatus);
        Assert.Equal(requested.Value.RowVersion + 1, returned.Value.RowVersion);

        var decisions = await service.ListDecisionsAsync(requested.Value.Id);
        Assert.Contains(decisions, decision => decision.Action == "return" && decision.Comment == "rework the quantity");
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.ReturnedEventType));
        Assert.Equal(1, await CountAuditActionAsync(tenantId, "approval.returned"));

        var invalid = await service.ReturnAsync(
            requested.Value.Id, "again", returned.Value.RowVersion, approver);
        Assert.False(invalid.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, invalid.Error.Code);
        Assert.Equal(ErrorType.Conflict, invalid.Error.Type);
        Assert.NotEqual(
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalInvalidState),
            PlatformErrorCodes.Arabic(PlatformErrorCodes.ApprovalInvalidState));
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.ReturnedEventType));
    }

    [Fact]
    public async Task Reassign_action_moves_active_step_and_blocks_self_or_post_vote_reassign()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        Assert.True((await service.CreatePolicyAsync(Policy(
            "po-reassign",
            new CreateApprovalStepRequest("user", [first], null, ApprovalRuleModes.Any)))).IsSuccess);
        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var missingReason = await service.ReassignAsync(
            requested.Value.Id, second, null, requested.Value.RowVersion, first);
        Assert.False(missingReason.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalActionReasonRequired, missingReason.Error.Code);

        var toRequester = await service.ReassignAsync(
            requested.Value.Id, requester, "hand back", requested.Value.RowVersion, first);
        Assert.False(toRequester.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalSelfApprovalDenied, toRequester.Error.Code);

        var toSelf = await service.ReassignAsync(
            requested.Value.Id, first, "same user", requested.Value.RowVersion, first);
        Assert.False(toSelf.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, toSelf.Error.Code);

        var reassigned = await service.ReassignAsync(
            requested.Value.Id, second, "handover", requested.Value.RowVersion, first);
        Assert.True(reassigned.IsSuccess, Describe(reassigned));
        Assert.Equal([second], reassigned.Value.ApproverIds);
        Assert.Equal(requested.Value.RowVersion + 1, reassigned.Value.RowVersion);
        Assert.Equal(1, await CountAuditActionAsync(tenantId, "approval.reassigned"));
        Assert.Equal(2, await CountOutboxAsync(requested.Value.Id, ApprovalRequestedEventV1.EventTypeName));

        var oldApprover = await service.DecideAsync(
            requested.Value.Id, true, null, reassigned.Value.RowVersion, first);
        Assert.False(oldApprover.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalNotApprover, oldApprover.Error.Code);

        var approved = await service.DecideAsync(
            requested.Value.Id, true, null, reassigned.Value.RowVersion, second);
        Assert.True(approved.IsSuccess, Describe(approved));
        Assert.Equal("approved", approved.Value.Status);

        var afterComplete = await service.ReassignAsync(
            requested.Value.Id, first, "too late", approved.Value.RowVersion, second);
        Assert.False(afterComplete.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, afterComplete.Error.Code);

        // A step that already has a vote cannot be reassigned.
        var voteTenant = Guid.CreateVersion7();
        var voteFirst = Guid.CreateVersion7();
        var voteSecond = Guid.CreateVersion7();
        var voteService = CreateService(voteTenant);
        Assert.True((await voteService.CreatePolicyAsync(Policy(
            "po-reassign-vote",
            new CreateApprovalStepRequest("user", [voteFirst, voteSecond], null, ApprovalRuleModes.All)))).IsSuccess);
        var voteRequest = await voteService.RequestAsync(Request(Guid.CreateVersion7(), 500m), Guid.CreateVersion7());
        Assert.True(voteRequest.IsSuccess, Describe(voteRequest));
        var vote = await voteService.DecideAsync(
            voteRequest.Value.Id, true, null, voteRequest.Value.RowVersion, voteFirst);
        Assert.True(vote.IsSuccess, Describe(vote));
        var afterVote = await voteService.ReassignAsync(
            voteRequest.Value.Id, Guid.CreateVersion7(), "after vote", vote.Value.RowVersion, voteSecond);
        Assert.False(afterVote.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, afterVote.Error.Code);
    }

    [Fact]
    public async Task Cancel_action_closes_instance_and_rejects_invalid_transitions()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        Assert.True((await service.CreatePolicyAsync(Policy(
            "po-cancel",
            new CreateApprovalStepRequest("user", [approver], null, ApprovalRuleModes.Any)))).IsSuccess);
        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));

        var missingReason = await service.CancelAsync(requested.Value.Id, null, requested.Value.RowVersion, requester);
        Assert.False(missingReason.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalActionReasonRequired, missingReason.Error.Code);

        var strangerCancel = await service.CancelAsync(
            requested.Value.Id, "not mine", requested.Value.RowVersion, stranger);
        Assert.False(strangerCancel.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalNotAllowed, strangerCancel.Error.Code);

        var cancelled = await service.CancelAsync(
            requested.Value.Id, "duplicate request", requested.Value.RowVersion, requester);
        Assert.True(cancelled.IsSuccess, Describe(cancelled));
        Assert.Equal("cancelled", cancelled.Value.Status);
        Assert.Equal("cancelled", cancelled.Value.ActiveStepStatus);
        Assert.Equal(requested.Value.RowVersion + 1, cancelled.Value.RowVersion);
        Assert.Contains(await service.ListDecisionsAsync(requested.Value.Id), d => d.Action == "cancel");
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.CancelledEventType));
        Assert.Equal(1, await CountAuditActionAsync(tenantId, "approval.cancelled"));

        var invalid = await service.CancelAsync(
            requested.Value.Id, "again", cancelled.Value.RowVersion, requester);
        Assert.False(invalid.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalInvalidState, invalid.Error.Code);
        Assert.Equal(ErrorType.Conflict, invalid.Error.Type);
        Assert.NotEqual(
            PlatformErrorCodes.English(PlatformErrorCodes.ApprovalInvalidState),
            PlatformErrorCodes.Arabic(PlatformErrorCodes.ApprovalInvalidState));

        var approveAfterCancel = await service.DecideAsync(
            requested.Value.Id, true, null, cancelled.Value.RowVersion, approver);
        Assert.False(approveAfterCancel.IsSuccess);
        Assert.Equal(PlatformErrorCodes.ApprovalAlreadyDecided, approveAfterCancel.Error.Code);
        Assert.Equal(1, await CountOutboxAsync(requested.Value.Id, ApprovalOutcomeEvent.CancelledEventType));
    }

    [Fact]
    public async Task Advancing_to_next_step_closes_previous_step_tasks_and_cancel_closes_next_tasks()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await InsertUserAsync(tenantId, requester, $"requester-{requester:N}@test.local");
        await InsertUserAsync(tenantId, first, $"first-{first:N}@test.local");
        await InsertUserAsync(tenantId, second, $"second-{second:N}@test.local");

        var config = CreateConfiguration();
        var service = CreateService(tenantId);
        Assert.True((await service.CreatePolicyAsync(Policy(
            "po-tasks",
            new CreateApprovalStepRequest("user", [first], null, ApprovalRuleModes.Any),
            new CreateApprovalStepRequest("user", [second], null, ApprovalRuleModes.Any)))).IsSuccess);

        var requested = await service.RequestAsync(Request(requester, 500m), requester);
        Assert.True(requested.IsSuccess, Describe(requested));
        var recordId = requested.Value.RecordId;

        var tenantContext = new MutableTenantContext(tenantId);
        var auditLog = new PostgresAuditLog(clock: new SystemClock(new FixedTimeProvider(FixedNow)));
        var tasks = new PostgresTaskService(
            config, tenantContext, new DummyAuthorizationContext(), auditLog, new FixedTimeProvider(FixedNow));
        Assert.True(await tasks.ProjectApprovalTaskAsync(
            tenantId, requested.Value.Id, RecordType, recordId, "PO-TEST", first, null, requester));

        var decided = await service.DecideAsync(requested.Value.Id, true, null, requested.Value.RowVersion, first);
        Assert.True(decided.IsSuccess, Describe(decided));
        Assert.Equal(2, decided.Value.CurrentStep);

        var services = new ServiceCollection().AddScoped<ITaskService>(_ => tasks);
        await using var provider = services.BuildServiceProvider();
        var requestedHandler = new ApprovalTaskRequestedHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalTaskRequestedHandler>.Instance);
        var nextPayload = ApprovalRequestedEventV1.Create(
            requested.Value.Id, RecordType, recordId, "PO-TEST", "pending", 500m, "EGP", [second], requester);
        await requestedHandler.HandleAsync(new EventEnvelope<ApprovalRequestedEventV1>(
            Guid.CreateVersion7(), ApprovalRequestedEventV1.EventTypeName, FixedNow,
            tenantId, null, first, Guid.CreateVersion7(), null, nextPayload));

        var afterAdvance = await ReadApprovalTaskStatusesAsync(tenantId, recordId);
        Assert.Equal("done", afterAdvance[first]);
        Assert.Equal("open", afterAdvance[second]);

        var cancelled = await service.CancelAsync(
            requested.Value.Id, "no longer needed", decided.Value.RowVersion, requester);
        Assert.True(cancelled.IsSuccess, Describe(cancelled));
        var outcomeHandler = new ApprovalOutcomeTaskHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalOutcomeTaskHandler>.Instance);
        await outcomeHandler.HandleAsync(new EventEnvelope<ApprovalOutcomeEvent>(
            Guid.CreateVersion7(), ApprovalOutcomeEvent.CancelledEventType, FixedNow,
            tenantId, null, requester, Guid.CreateVersion7(), null,
            new ApprovalOutcomeEvent(
                requested.Value.Id, RecordType, recordId, "cancelled", 500m, "EGP",
                "no longer needed", "PO-TEST", requester)));

        var afterCancel = await ReadApprovalTaskStatusesAsync(tenantId, recordId);
        Assert.NotEqual("open", afterCancel[second]);
        Assert.Equal(1, await CountAuditActionAsync(tenantId, "approval.cancelled"));
    }

    [Fact]
    public async Task Escalation_job_emits_reminder_and_escalation_once_per_overdue_step_and_is_tenant_scoped()
    {
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var requesterA = Guid.CreateVersion7();
        var approverA = Guid.CreateVersion7();
        var escalationApprover = Guid.CreateVersion7();
        var requesterB = Guid.CreateVersion7();
        var approverB = Guid.CreateVersion7();
        var serviceA = CreateService(tenantA);
        var serviceB = CreateService(tenantB);

        Assert.True((await serviceA.CreatePolicyAsync(Policy(
            "po-escalation",
            new CreateApprovalStepRequest(
                "user", [approverA], null, ApprovalRuleModes.Any, null, 24, [escalationApprover])))).IsSuccess);
        Assert.True((await serviceB.CreatePolicyAsync(Policy(
            "po-escalation-b",
            new CreateApprovalStepRequest(
                "user", [approverB], null, ApprovalRuleModes.Any, null, 1)))).IsSuccess);
        var requestA = await serviceA.RequestAsync(Request(requesterA, 500m), requesterA);
        var requestB = await serviceB.RequestAsync(Request(requesterB, 500m), requesterB);
        Assert.True(requestA.IsSuccess, Describe(requestA));
        Assert.True(requestB.IsSuccess, Describe(requestB));

        var earlyNow = FixedNow.AddHours(1);
        var earlyConfig = CreateConfiguration();
        var earlyProcessor = new ApprovalEscalationProcessor(
            earlyConfig, new FixedTimeProvider(earlyNow));
        await using (var earlyProvider = new ServiceCollection()
            .AddScoped(_ => earlyProcessor)
            .BuildServiceProvider())
        {
            var earlyJob = new ApprovalEscalationJob(
                earlyProvider.GetRequiredService<IServiceScopeFactory>(), new FixedTimeProvider(earlyNow));
            await earlyJob.RunAsync(JobContext(tenantA, earlyNow), CancellationToken.None);
        }

        Assert.Equal(0, await CountOutboxByTypeAsync(tenantA, ApprovalOverdueEventV1.EventTypeName));

        var laterNow = FixedNow.AddHours(25);
        var processor = new ApprovalEscalationProcessor(
            CreateConfiguration(), new FixedTimeProvider(laterNow));
        await using var provider = new ServiceCollection()
            .AddScoped(_ => processor)
            .BuildServiceProvider();
        var job = new ApprovalEscalationJob(
            provider.GetRequiredService<IServiceScopeFactory>(), new FixedTimeProvider(laterNow));
        Assert.Equal("0 * * * *", job.Cron);
        Assert.Equal("platform_approval_escalation", job.JobName);

        await job.RunAsync(JobContext(tenantA, laterNow), CancellationToken.None);
        Assert.Equal(2, await CountOutboxByTypeAsync(tenantA, ApprovalOverdueEventV1.EventTypeName));
        Assert.Equal(0, await CountOutboxByTypeAsync(tenantB, ApprovalOverdueEventV1.EventTypeName));

        var kinds = await ReadOverdueKindsAsync(tenantA);
        Assert.Equal(2, kinds.Count);
        Assert.Contains(ApprovalOverdueEventV1.ReminderKind, kinds);
        Assert.Contains(ApprovalOverdueEventV1.EscalationKind, kinds);
        var stepApprovers = await ReadStepApproverIdsAsync(tenantA, requestA.Value.Id);
        Assert.Contains(approverA, stepApprovers);
        Assert.Contains(escalationApprover, stepApprovers);
        // Tenant B's overdue step is still untouched because the job ran only in tenant A's scope.
        Assert.Equal(1L, await CountOverdueUnprocessedAsync(tenantB, requestB.Value.Id));

        await job.RunAsync(JobContext(tenantA, laterNow), CancellationToken.None);
        Assert.Equal(2, await CountOutboxByTypeAsync(tenantA, ApprovalOverdueEventV1.EventTypeName));

        await job.RunAsync(JobContext(tenantB, laterNow), CancellationToken.None);
        Assert.Equal(1, await CountOutboxByTypeAsync(tenantB, ApprovalOverdueEventV1.EventTypeName));
        Assert.Equal(2, await CountOutboxByTypeAsync(tenantA, ApprovalOverdueEventV1.EventTypeName));
    }

    [Fact]
    public async Task Simulate_returns_full_filtered_chain_with_delegates_and_zero_db_mutations()
    {
        var tenantId = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();
        var step1Approver = Guid.CreateVersion7();
        var step2First = Guid.CreateVersion7();
        var step2Second = Guid.CreateVersion7();
        var step3First = Guid.CreateVersion7();
        var step3Second = Guid.CreateVersion7();
        var step3Third = Guid.CreateVersion7();
        var delegateForStep2 = Guid.CreateVersion7();
        var expiredDelegate = Guid.CreateVersion7();
        var wrongScopeDelegate = Guid.CreateVersion7();
        var escalation = Guid.CreateVersion7();
        var service = CreateService(tenantId);

        var policy = await service.CreatePolicyAsync(Policy(
            "po-full-chain",
            new CreateApprovalStepRequest(
                "user", [step1Approver], null, ApprovalRuleModes.Any, null, 24, [escalation]),
            new CreateApprovalStepRequest("user", [step2First, step2Second], 1_000m, ApprovalRuleModes.All, null, 12),
            new CreateApprovalStepRequest(
                "user", [step3First, step3Second, step3Third], 5_000m, ApprovalRuleModes.NOf, 2, 6)));
        Assert.True(policy.IsSuccess, Describe(policy));
        Assert.Equal(24, policy.Value.Steps[0].TimeoutHours);
        Assert.Equal([escalation], policy.Value.Steps[0].EscalationApproverIds);

        Assert.True((await service.CreateDelegationAsync(
            step2First, new CreateApprovalDelegationRequest(
                delegateForStep2, FixedNow.AddHours(-1), FixedNow.AddHours(2), "procurement"))).IsSuccess);
        Assert.True((await service.CreateDelegationAsync(
            step2Second, new CreateApprovalDelegationRequest(
                expiredDelegate, FixedNow.AddDays(-2), FixedNow.AddHours(-1), "procurement"))).IsSuccess);
        Assert.True((await service.CreateDelegationAsync(
            step1Approver, new CreateApprovalDelegationRequest(
                wrongScopeDelegate, FixedNow.AddHours(-1), FixedNow.AddHours(2), "contracts"))).IsSuccess);

        var before = await SnapshotCountsAsync(tenantId);
        var simulated = await service.SimulateAsync(new ApprovalSimulationRequest(
            RecordType, 5_000m, "EGP", null, null, DateOnly.FromDateTime(FixedNow.UtcDateTime)));
        var after = await SnapshotCountsAsync(tenantId);

        Assert.Equal("po-full-chain", simulated.PolicyCode);
        Assert.NotNull(simulated.Steps);
        Assert.Equal(3, simulated.Steps!.Count);
        Assert.Equal([1, 2, 3], simulated.Steps.Select(step => step.Order));
        Assert.Equal([ApprovalRuleModes.Any, ApprovalRuleModes.All, ApprovalRuleModes.NOf],
            simulated.Steps.Select(step => step.RuleMode));
        Assert.Equal(2, simulated.Steps[2].NOf);
        Assert.Equal([1_000m, 5_000m], simulated.Steps.Skip(1).Select(step => step.LimitAmount!.Value));
        Assert.Equal([step1Approver], simulated.Steps[0].ApproverIds);
        Assert.Empty(simulated.Steps[0].DelegateIds);
        Assert.Equal([step2First, step2Second], simulated.Steps[1].ApproverIds);
        Assert.Equal([delegateForStep2], simulated.Steps[1].DelegateIds);
        Assert.Equal([step3First, step3Second, step3Third], simulated.Steps[2].ApproverIds);
        Assert.Equal(before, after);

        var low = await service.SimulateAsync(new ApprovalSimulationRequest(
            RecordType, 500m, "EGP", null, null, DateOnly.FromDateTime(FixedNow.UtcDateTime)));
        Assert.Single(low.Steps!);
        Assert.Equal(before, await SnapshotCountsAsync(tenantId));
    }

    [Fact]
    public async Task Default_policy_seeding_is_idempotent_and_seeds_po_variation_and_write_off()
    {
        var tenantId = Guid.CreateVersion7();
        var seeder = new DefaultApprovalPolicySeeder(CreateConfiguration(), new FixedTimeProvider(FixedNow));

        Assert.Equal(3, await seeder.EnsureDefaultsAsync(tenantId, "egp"));
        Assert.Equal(0, await seeder.EnsureDefaultsAsync(tenantId, "EGP"));

        var service = CreateService(tenantId);
        var policies = await service.ListPoliciesAsync();
        Assert.Equal(3, policies.Count);
        Assert.Equal(
            [DefaultApprovalPolicySeeder.PurchaseOrderPolicyCode,
             DefaultApprovalPolicySeeder.VariationPolicyCode,
             DefaultApprovalPolicySeeder.WriteOffPolicyCode],
            policies.Select(policy => policy.Code));
        Assert.Equal(
            [ProcurementApprovalRecordTypes.PurchaseOrder, "contracts.variation", "cash.write_off"],
            policies.Select(policy => policy.RecordType));
        Assert.Equal(8, policies.Sum(policy => policy.Steps.Count));
        Assert.All(policies, policy => Assert.Equal("EGP", policy.Currency));
        Assert.Equal(DateOnly.FromDateTime(FixedNow.UtcDateTime), policies[0].EffectiveFrom);

        Assert.Equal(3, await CountPoliciesAsync(tenantId));
        Assert.Equal(8, await CountPolicyStepsAsync(tenantId));

        var otherTenant = Guid.CreateVersion7();
        Assert.Equal(3, await new DefaultApprovalPolicySeeder(CreateConfiguration(), new FixedTimeProvider(FixedNow))
            .EnsureDefaultsAsync(otherTenant, "SAR"));
        Assert.Equal(3, await CountPoliciesAsync(tenantId));
        Assert.Equal(3, await CountPoliciesAsync(otherTenant));
        Assert.Equal(8, await CountPolicyStepsAsync(otherTenant));
    }

    private PostgresApprovalService CreateService(Guid tenantId)
    {
        var clock = new FixedTimeProvider(FixedNow);
        var auditLog = new PostgresAuditLog(clock: new SystemClock(clock));
        return new PostgresApprovalService(
            CreateConfiguration(),
            new MutableTenantContext(tenantId),
            new EmptyApproverDirectory(),
            clock,
            auditLog);
    }

    private IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnectionString
            })
            .Build();

    private static JobContext JobContext(Guid tenantId, DateTimeOffset now) =>
        new(TenantId.From(tenantId), Guid.CreateVersion7(), new SystemClock(new FixedTimeProvider(now)));

    private static CreateApprovalPolicyRequest Policy(
        string code, params CreateApprovalStepRequest[] steps) =>
        new(
            code,
            RecordType,
            0m,
            null,
            "EGP",
            null,
            null,
            10,
            new DateOnly(2020, 1, 1),
            null,
            steps);

    private static CreateApprovalRequestRequest Request(Guid requester, decimal amount) =>
        new(RecordType, Guid.CreateVersion7(), null, amount, "EGP", null, null, null, "PO-TEST");

    private async Task InsertUserAsync(Guid tenantId, Guid userId, string email)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.users (id, tenant_id, email, full_name_en, status, locale)
            VALUES (@id, @tenantId, @email, 'Test User', 'invited', 'en');
            """;
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("email", email);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<Dictionary<Guid, string>> ReadApprovalTaskStatusesAsync(Guid tenantId, Guid recordId)
    {
        var result = new Dictionary<Guid, string>();
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT assignee_id, status
            FROM platform.tasks
            WHERE tenant_id = @tenantId AND entity_id = @recordId AND source_key LIKE 'approval:%';
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("recordId", recordId);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result[reader.GetGuid(0)] = reader.GetString(1);
        }

        return result;
    }

    private async Task<int> CountOutboxAsync(Guid aggregateId, string eventType)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.outbox WHERE aggregate_id = @id AND type = @type;";
        command.Parameters.AddWithValue("id", aggregateId);
        command.Parameters.AddWithValue("type", eventType);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CountOutboxByTypeAsync(Guid tenantId, string eventType)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.outbox WHERE tenant_id = @tenantId AND type = @type;";
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("type", eventType);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CountAuditActionAsync(Guid tenantId, string action)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.audit_log WHERE tenant_id = @tenantId AND action = @action;";
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("action", action);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CountPoliciesAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.approval_policies WHERE tenant_id = @tenantId;";
        command.Parameters.AddWithValue("tenantId", tenantId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CountPolicyStepsAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.approval_policy_steps WHERE tenant_id = @tenantId;";
        command.Parameters.AddWithValue("tenantId", tenantId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<List<string>> ReadOverdueKindsAsync(Guid tenantId)
    {
        var kinds = new List<string>();
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload->>'kind'
            FROM platform.outbox
            WHERE tenant_id = @tenantId AND type = @type
            ORDER BY occurred_at ASC, id ASC;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("type", ApprovalOverdueEventV1.EventTypeName);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            kinds.Add(reader.GetString(0));
        }

        return kinds;
    }

    private async Task<Guid[]> ReadStepApproverIdsAsync(Guid tenantId, Guid instanceId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT approver_ids FROM platform.approval_steps
            WHERE tenant_id = @tenantId AND instance_id = @instanceId AND step_order = 1;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("instanceId", instanceId);
        return (Guid[])(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountOverdueUnprocessedAsync(Guid tenantId, Guid instanceId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM platform.approval_steps
            WHERE tenant_id = @tenantId AND instance_id = @instanceId AND reminded_at IS NULL;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("instanceId", instanceId);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<(long Policies, long PolicySteps, long Instances, long Steps, long Decisions, long Delegations, long Outbox)> SnapshotCountsAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        return (
            await CountAsync(connection, "platform.approval_policies", tenantId),
            await CountAsync(connection, "platform.approval_policy_steps", tenantId),
            await CountAsync(connection, "platform.approval_instances", tenantId),
            await CountAsync(connection, "platform.approval_steps", tenantId),
            await CountAsync(connection, "platform.approval_decisions", tenantId),
            await CountAsync(connection, "platform.approval_delegations", tenantId),
            await CountAsync(connection, "platform.outbox", tenantId));
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {table} WHERE tenant_id = @tenantId;";
        command.Parameters.AddWithValue("tenantId", tenantId);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task SetSessionTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
        command.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Describe<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private sealed class MutableTenantContext : ITenantContext, ITenantSetter
    {
        public MutableTenantContext() { }

        public MutableTenantContext(Guid tenantId) => Current = TenantId.From(tenantId);

        public bool HasTenant => Current.Value != Guid.Empty;

        public TenantId Current { get; private set; }

        public void SetTenant(TenantId tenantId) => Current = tenantId;

        public IDisposable BeginScope(TenantId tenantId)
        {
            var previous = Current;
            Current = tenantId;
            return new Scope(this, previous);
        }

        private sealed class Scope(MutableTenantContext owner, TenantId previous) : IDisposable
        {
            public void Dispose() => owner.Current = previous;
        }
    }

    private sealed class EmptyApproverDirectory : IApproverDirectory
    {
        public Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(
            ApprovalResolutionRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverCandidate>>([]);
    }

    private sealed class DummyAuthorizationContext : IAuthorizationContext
    {
        public Task<bool> HasPermissionAsync(
            Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<EffectivePermissionScope> GetPermissionScopeAsync(
            Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectivePermissionScope.None);

        public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
            Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EffectiveAuthorizationSnapshot([], new Dictionary<string, FieldScope>()));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
