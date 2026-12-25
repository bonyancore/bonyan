using System.Security.Cryptography;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

/// <summary>
/// Live PostgreSQL integration tests for PLT-114 proving that real <see cref="AsyncLocalUserContext"/>
/// and <see cref="OutboxDispatcher"/> propagate actor IDs into entity metadata (<c>created_by</c>,
/// <c>updated_by</c>) and hash-chained <c>platform.audit_log</c> (<c>user_id</c>, <c>actor_type</c>).
/// </summary>
public sealed class LivePostgreSqlUserContextTests : IAsyncLifetime
{
    private static readonly DateTimeOffset FixedNow = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string? _localTempDbName;
    private string? _localServerConnStr;
    private bool _postgresAvailable;

    public async Task InitializeAsync()
    {
        var customAdminConn = Environment.GetEnvironmentVariable("BONYAN_TEST_PG_ADMIN_CONN");
        if (!string.IsNullOrWhiteSpace(customAdminConn))
        {
            await InitializeOnExistingPostgresAsync(customAdminConn);
            _postgresAvailable = true;
        }
        else
        {
            try
            {
                _container = new PostgreSqlBuilder("postgres:17-alpine")
                    .WithDatabase("bonyan_plt114_test")
                    .WithUsername("postgres")
                    .WithPassword("postgres")
                    .Build();
                await _container.StartAsync();
                _adminConnStr = _container.GetConnectionString();
                _postgresAvailable = true;
            }
            catch
            {
                _container = null;
                try
                {
                    await InitializeOnExistingPostgresAsync("Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres");
                    _postgresAvailable = true;
                }
                catch
                {
                    _postgresAvailable = false;
                    return;
                }
            }
        }

        await using (var roleConn = new NpgsqlConnection(_adminConnStr))
        {
            await roleConn.OpenAsync();
            await using var roleCmd = roleConn.CreateCommand();
            roleCmd.CommandText = """
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app NOLOGIN;
                    END IF;
                END $$;
                """;
            await roleCmd.ExecuteNonQueryAsync();
        }

        var tenantCtx = new AsyncLocalTenantContext();
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_adminConnStr)
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

        await using (var ctx = new PlatformDbContext(options, tenantCtx))
        {
            await ctx.Database.MigrateAsync();
        }

        await using var conn = new NpgsqlConnection(_adminConnStr);
        await conn.OpenAsync();
        await using var ddl = conn.CreateCommand();
        ddl.CommandText = """
            CREATE TABLE IF NOT EXISTS platform.plt114_test_audited_items (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                name text NOT NULL,
                created_at timestamptz NOT NULL,
                created_by uuid NULL,
                updated_at timestamptz NOT NULL,
                updated_by uuid NULL
            );
            """;
        await ddl.ExecuteNonQueryAsync();
    }

    private async Task InitializeOnExistingPostgresAsync(string serverConnStr)
    {
        _localServerConnStr = serverConnStr;
        _localTempDbName = ValidateTempDbName(
            "bonyan_plt114_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant());
        await using var conn = new NpgsqlConnection(serverConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = string.Concat("CREATE DATABASE \"", _localTempDbName, "\";");
        await cmd.ExecuteNonQueryAsync();
        _adminConnStr = new NpgsqlConnectionStringBuilder(serverConnStr) { Database = _localTempDbName }.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (_localServerConnStr is not null && _localTempDbName is not null)
        {
            try
            {
                var safeDbName = ValidateTempDbName(_localTempDbName);
                await using var conn = new NpgsqlConnection(_localServerConnStr);
                await conn.OpenAsync();
                await using var terminate = conn.CreateCommand();
                terminate.CommandText = """
                    SELECT pg_terminate_backend(pid)
                    FROM pg_stat_activity
                    WHERE datname = @dbName AND pid <> pg_backend_pid();
                    """;
                terminate.Parameters.AddWithValue("dbName", safeDbName);
                await terminate.ExecuteNonQueryAsync();

                await using var drop = conn.CreateCommand();
                drop.CommandText = string.Concat("DROP DATABASE IF EXISTS \"", safeDbName, "\";");
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
                // Best-effort cleanup of temp database.
            }
        }
    }

    private static string ValidateTempDbName(string name)
    {
        if (string.IsNullOrEmpty(name) || !name.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
        {
            throw new InvalidOperationException($"Unsafe temporary database identifier: '{name}'.");
        }

        return name;
    }

    [Fact]
    public async Task WorkerOutboxDelivery_PopulatesCreatedByUpdatedByAndAuditLogActor_OnLivePostgreSql()
    {
        Assert.True(_postgresAvailable, "PostgreSQL / Testcontainers is not available in this environment.");

        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var auditLog = new PostgresAuditLog(clock: clock);

        var tenantId = Ids.New();
        var humanActorId = Ids.New();

        await using (var seedDb = new PlatformDbContext(
            new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_adminConnStr).UseSnakeCaseNamingConvention().Options,
            tenantContext))
        {
            seedDb.Tenants.Add(Tenant.Create(tenantId, "plt114-" + tenantId.ToString("N")[..6], "شركة", "PLT-114 Co", "growth"));
            await seedDb.SaveChangesAsync();
        }

        var repo = new InMemoryOutboxRepository();
        var humanMsg = new OutboxMessage
        {
            Id = Ids.New(),
            TenantId = tenantId,
            AggregateType = "plt114_item",
            AggregateId = Ids.New(),
            AggregateVersion = 1,
            Type = "platform.test.human_mutation.v1",
            Payload = "{}",
            OccurredAt = FixedNow.AddMinutes(-1),
            NextAttemptAt = FixedNow.AddMinutes(-1),
            CorrelationId = Ids.New(),
            ActorId = humanActorId
        };
        var systemMsg = new OutboxMessage
        {
            Id = Ids.New(),
            TenantId = tenantId,
            AggregateType = "plt114_item",
            AggregateId = Ids.New(),
            AggregateVersion = 1,
            Type = "platform.test.system_mutation.v1",
            Payload = "{}",
            OccurredAt = FixedNow.AddMinutes(-1),
            NextAttemptAt = FixedNow.AddMinutes(-1),
            CorrelationId = Ids.New(),
            ActorId = null
        };
        repo.Add(humanMsg);
        repo.Add(systemMsg);

        var humanItemId = Ids.New();
        var systemItemId = Ids.New();

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            async (msg, ct) =>
            {
                await using var db = CreateAuditedDb(tenantContext, userContext, clock, auditLog);
                await using var tx = await db.Database.BeginTransactionAsync(ct);

                var itemId = msg.Id == humanMsg.Id ? humanItemId : systemItemId;
                var name = msg.Id == humanMsg.Id ? "human-created" : "system-created";
                db.Items.Add(new Plt114AuditedItem { Id = itemId, Name = name });

                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            },
            workerId: "plt114-live-pg-worker",
            clock: clock,
            userContextSetter: userContext);

        await dispatcher.ProcessBatchAsync();

        await using var conn = new NpgsqlConnection(_adminConnStr);
        await conn.OpenAsync();

        await using (var itemCmd = conn.CreateCommand())
        {
            itemCmd.CommandText = """
                SELECT id, created_by, updated_by
                FROM platform.plt114_test_audited_items
                WHERE id = ANY(@ids);
                """;
            itemCmd.Parameters.AddWithValue("ids", new[] { humanItemId, systemItemId });

            var itemRows = new Dictionary<Guid, (Guid? CreatedBy, Guid? UpdatedBy)>();
            await using var reader = await itemCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var id = reader.GetGuid(0);
                var createdBy = reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1);
                var updatedBy = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2);
                itemRows[id] = (createdBy, updatedBy);
            }

            Assert.Equal(humanActorId, itemRows[humanItemId].CreatedBy);
            Assert.Equal(humanActorId, itemRows[humanItemId].UpdatedBy);
            Assert.Null(itemRows[systemItemId].CreatedBy);
            Assert.Null(itemRows[systemItemId].UpdatedBy);
        }

        await using (var auditCmd = conn.CreateCommand())
        {
            auditCmd.CommandText = """
                SELECT entity_id, user_id, actor_type
                FROM platform.audit_log
                WHERE tenant_id = @tid AND entity_id = ANY(@ids);
                """;
            auditCmd.Parameters.AddWithValue("tid", tenantId);
            auditCmd.Parameters.AddWithValue("ids", new[] { humanItemId, systemItemId });

            var auditRows = new Dictionary<Guid, (Guid? UserId, string ActorType)>();
            await using var reader = await auditCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var entityId = reader.GetGuid(0);
                var userId = reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1);
                var actorType = reader.GetString(2);
                auditRows[entityId] = (userId, actorType);
            }

            Assert.True(auditRows.ContainsKey(humanItemId));
            Assert.Equal(humanActorId, auditRows[humanItemId].UserId);
            Assert.Equal("user", auditRows[humanItemId].ActorType);

            Assert.True(auditRows.ContainsKey(systemItemId));
            Assert.Null(auditRows[systemItemId].UserId);
            Assert.Equal("system", auditRows[systemItemId].ActorType);
        }
    }

    private Plt114AuditedDbContext CreateAuditedDb(
        AsyncLocalTenantContext tenantContext,
        AsyncLocalUserContext userContext,
        IClock clock,
        PostgresAuditLog auditLog)
    {
        var options = new DbContextOptionsBuilder<Plt114AuditedDbContext>()
            .UseNpgsql(_adminConnStr)
            .AddInterceptors(
                new AuditSaveChangesInterceptor(tenantContext, userContext, clock),
                new AuditLogSaveChangesInterceptor(auditLog, tenantContext, userContext),
                new ContextStateCommandInterceptor(),
                new TenantSessionInterceptor(tenantContext),
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(tenantContext))
            .Options;

        return new Plt114AuditedDbContext(options);
    }

    private sealed class Plt114AuditedItem : IAuditableEntity, ITenantScopedEntity, IAuditLoggedEntity
    {
        public Guid Id { get; set; }
        public TenantId TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
        public DateTime UpdatedAt { get; set; }
        public Guid? UpdatedBy { get; set; }

        public string AuditModuleCode => "platform";
        public string AuditEntityType => "plt114_item";
        public Guid? AuditEntityId => Id;
        public Guid? AuditProjectId => null;
    }

    private sealed class Plt114AuditedDbContext(DbContextOptions<Plt114AuditedDbContext> options) : DbContext(options)
    {
        public DbSet<Plt114AuditedItem> Items => Set<Plt114AuditedItem>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Plt114AuditedItem>(e =>
            {
                e.ToTable("plt114_test_audited_items", "platform");
                e.HasKey(x => x.Id);
                e.Property(x => x.Id).HasColumnName("id");
                e.Property(x => x.TenantId)
                    .HasColumnName("tenant_id")
                    .HasConversion(v => v.Value, v => TenantId.From(v));
                e.Property(x => x.Name).HasColumnName("name");
                e.Property(x => x.CreatedAt).HasColumnName("created_at");
                e.Property(x => x.CreatedBy).HasColumnName("created_by");
                e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
                e.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            });
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }
}
