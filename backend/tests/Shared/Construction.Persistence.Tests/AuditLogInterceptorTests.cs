using System.Data;
using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Persistence.Tests;

public sealed class AuditLogInterceptorTests
{
    private sealed class SampleAuditedEntity : ITenantScopedEntity, IAuditLoggedEntity
    {
        public Guid Id { get; set; }
        public TenantId TenantId { get; set; }
        public string Name { get; set; } = string.Empty;

        [AuditMasked]
        public string SecretCode { get; set; } = string.Empty;

        public string AuditEntityType => "sample_audited";
        public Guid? AuditEntityId => Id;
        public Guid? AuditProjectId => null;
        public string AuditModuleCode => "platform";
    }

    private sealed class AuditedTestDbContext(
        DbContextOptions<AuditedTestDbContext> options,
        ITenantContext tenantContext) : ModuleDbContext(options, "test", tenantContext)
    {
        public DbSet<SampleAuditedEntity> Samples => Set<SampleAuditedEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<SampleAuditedEntity>().HasKey(e => e.Id);
            base.OnModelCreating(modelBuilder);
        }
    }

    private sealed class StubTenantContext(TenantId tenantId) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => tenantId;
    }

    private sealed class StubUserContext(Guid userId) : IUserContext
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }

    private sealed class RecordingAuditTrailWriter : IAuditTrailWriter
    {
        public List<AuditTrailRecord> Records { get; } = [];
        public Exception? ThrowOnWrite { get; set; }

        public Task WriteAsync(
            DbConnection connection,
            DbTransaction transaction,
            AuditTrailRecord record,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnWrite is not null)
            {
                throw ThrowOnWrite;
            }

            Records.Add(record);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void SaveChanges_Sync_ThrowsNotSupportedForAuditLoggedEntity()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        db.Samples.Add(new SampleAuditedEntity { Id = Guid.NewGuid(), TenantId = tenantId, Name = "A" });

        Assert.Throws<NotSupportedException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task SaveChangesAsync_AcceptAllChangesFalse_ThrowsNotSupportedForAuditLoggedEntity()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        await using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        db.Samples.Add(new SampleAuditedEntity { Id = Guid.NewGuid(), TenantId = tenantId, Name = "A" });

        await Assert.ThrowsAsync<NotSupportedException>(
            () => db.SaveChangesAsync(acceptAllChangesOnSuccess: false));
    }

    [Fact]
    public async Task AuditLogSaveChangesInterceptor_RejectsMissingExplicitTransaction()
    {
        var tenantId = TenantId.New();
        var writer = new RecordingAuditTrailWriter();
        var interceptor = new AuditLogSaveChangesInterceptor(
            writer,
            new StubTenantContext(tenantId),
            new StubUserContext(Guid.NewGuid()));

        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        db.Samples.Add(new SampleAuditedEntity { Id = Guid.NewGuid(), TenantId = tenantId, Name = "A" });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("explicit", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(writer.Records);
    }

    [Fact]
    public void ContextTransactionState_EnforcesMonotonicOutcomesAndTerminalFailClosed()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        var state = ContextTransactionState.For(db);

        // Fresh context is usable
        state.EnsureUsableForDatabaseOperation(db, "initial");

        // Mark audit failure -> terminal, blocks subsequent operations
        state.MarkAuditWriteFailed("Simulated audit failure");
        Assert.True(state.AuditFailed);
        Assert.Equal(ContextUsability.Terminal, state.Usability);
        Assert.Throws<InvalidOperationException>(() => state.EnsureUsableForDatabaseOperation(db, "after-audit-failure"));

        // Monotonic terminal outcome: OutcomeUnknown cannot regress to Committed or RolledBack
        state.MarkTerminalOutcomeUnknown("Commit failed");
        Assert.Equal(TransactionOutcome.OutcomeUnknown, state.Outcome);
        state.MarkCommitSucceeded();
        Assert.Equal(TransactionOutcome.OutcomeUnknown, state.Outcome);
        state.MarkRollbackSucceeded();
        Assert.Equal(TransactionOutcome.OutcomeUnknown, state.Outcome);
    }

    [Fact]
    public void SingleContextTransactionGuard_RejectsSecondDbContextSharingSameDbTransaction()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db1 = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        using var db2 = new AuditedTestDbContext(options, new StubTenantContext(tenantId));

        var guard = new SingleContextTransactionGuardInterceptor();
        using var fakeTx = new FakeDbTransaction();
        using var fakeConn = new FakeDbConnection();

        var ev1 = new Microsoft.EntityFrameworkCore.Diagnostics.TransactionEventData(
            new Microsoft.EntityFrameworkCore.Diagnostics.EventDefinition(
                new StubLoggingOptions(),
                Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.TransactionUsed,
                Microsoft.Extensions.Logging.LogLevel.Debug,
                "TransactionUsed",
                _ => (_, _) => { }),
            (_, _) => string.Empty,
            fakeTx,
            db1,
            Guid.NewGuid(),
            Guid.NewGuid(),
            async: false,
            DateTimeOffset.UtcNow);

        var ev2 = new Microsoft.EntityFrameworkCore.Diagnostics.TransactionEventData(
            new Microsoft.EntityFrameworkCore.Diagnostics.EventDefinition(
                new StubLoggingOptions(),
                Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.TransactionUsed,
                Microsoft.Extensions.Logging.LogLevel.Debug,
                "TransactionUsed",
                _ => (_, _) => { }),
            (_, _) => string.Empty,
            fakeTx,
            db2,
            Guid.NewGuid(),
            Guid.NewGuid(),
            async: false,
            DateTimeOffset.UtcNow);

        guard.TransactionUsed(fakeConn, ev1, fakeTx);

        var ex = Assert.Throws<InvalidOperationException>(() => guard.TransactionUsed(fakeConn, ev2, fakeTx));
        Assert.Contains("DbContext", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuditLogSaveChangesInterceptor_IsolatesPendingStatePerDbContext_AndCleansUpOnFailure()
    {
        var tenantId = TenantId.New();
        var writer = new RecordingAuditTrailWriter();
        var sharedInterceptor = new AuditLogSaveChangesInterceptor(
            writer,
            new StubTenantContext(tenantId),
            new StubUserContext(Guid.NewGuid()));

        var options1 = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(sharedInterceptor)
            .Options;
        var options2 = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(sharedInterceptor)
            .Options;

        await using var db1 = new AuditedTestDbContext(options1, new StubTenantContext(tenantId));
        await using var db2 = new AuditedTestDbContext(options2, new StubTenantContext(tenantId));

        db1.Samples.Add(new SampleAuditedEntity { Id = Guid.NewGuid(), TenantId = tenantId, Name = "Ctx1" });
        db2.Samples.Add(new SampleAuditedEntity { Id = Guid.NewGuid(), TenantId = tenantId, Name = "Ctx2" });

        // Begin SavingChangesAsync on both DbContexts using the SAME scoped interceptor instance
        var evDef = new Microsoft.EntityFrameworkCore.Diagnostics.EventDefinition(
            new StubLoggingOptions(),
            Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.SaveChangesStarting,
            Microsoft.Extensions.Logging.LogLevel.Debug,
            "SaveChangesStarting",
            _ => (_, _) => { });

        var saveEv1 = new Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData(evDef, (_, _) => string.Empty, db1);
        var saveEv2 = new Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData(evDef, (_, _) => string.Empty, db2);

        await sharedInterceptor.SavingChangesAsync(saveEv1, default);
        await sharedInterceptor.SavingChangesAsync(saveEv2, default);

        // Simulate SaveChangesFailedAsync on db1 ONLY -> db1 becomes terminal, db2 remains unaffected & usable
        var failEv1 = new Microsoft.EntityFrameworkCore.Diagnostics.DbContextErrorEventData(
            evDef, (_, _) => string.Empty, db1, new InvalidOperationException("Simulated db1 failure"));
        await sharedInterceptor.SaveChangesFailedAsync(failEv1);

        var state1 = ContextTransactionState.For(db1);
        var state2 = ContextTransactionState.For(db2);
        Assert.True(state1.AuditFailed);
        Assert.Equal(ContextUsability.Terminal, state1.Usability);
        Assert.False(state2.AuditFailed);
        Assert.Equal(ContextUsability.Usable, state2.Usability);

        // Simulate EF Core accepting changes on db2 before SavedChangesAsync; db2's pending state was not clobbered by db1
        db2.ChangeTracker.AcceptAllChanges();
        var completedEv2 = new Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesCompletedEventData(
            evDef, (_, _) => string.Empty, db2, entitiesSavedCount: 1);
        var result = await sharedInterceptor.SavedChangesAsync(completedEv2, 1);
        Assert.Equal(1, result);
        Assert.False(state2.AuditFailed);
        Assert.Equal(ContextUsability.Usable, state2.Usability);
    }

    [Fact]
    public void PrimaryException_IsPreserved_WhenRollbackAndDisposeThrow_AndContextBecomesTerminalOutcomeUnknown()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        var state = ContextTransactionState.For(db);
        using var fakeTx = new FakeDbTransaction();

        state.MarkStartedOrUsed(fakeTx);
        state.MarkAuditWriteFailed("Primary audit persistence failure");

        var primary = new InvalidOperationException("Primary audit persistence failure");
        static void DisposeThrowing() => throw new ObjectDisposedException("Simulated dispose failure");

        var caught = Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            Exception? primaryException = null;
            try
            {
                throw primary;
            }
            catch (Exception ex)
            {
                primaryException = ex;
                try
                {
                    state.MarkRollingBackPreProvider();
                    var rollbackEx = new IOException("Simulated network drop during rollback");
                    state.RecordTransactionFailure("Rollback", rollbackEx, soleLifecycleInvariantHolds: true);
                    throw rollbackEx;
                }
                catch
                {
                    // Cleanup rollback failure must NOT mask primary exception
                }

                throw;
            }
            finally
            {
                try
                {
                    DisposeThrowing();
                }
                catch when (primaryException is not null)
                {
                    // Cleanup dispose failure must NOT mask primary exception
                }
            }
        }));

        Assert.Same(primary, caught);
        Assert.Equal(TransactionOutcome.OutcomeUnknown, state.Outcome);
        Assert.Equal(ContextUsability.Terminal, state.Usability);
        Assert.Throws<InvalidOperationException>(() => state.EnsureUsableForDatabaseOperation(db, "post-rollback-failure"));
    }

    [Fact]
    public void SingleContextTransactionGuard_RejectsSecondApplicationTransactionAfterCommitSucceeded()
    {
        var tenantId = TenantId.New();
        var options = new DbContextOptionsBuilder<AuditedTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db = new AuditedTestDbContext(options, new StubTenantContext(tenantId));
        var guard = new SingleContextTransactionGuardInterceptor();
        using var fakeTx = new FakeDbTransaction();
        using var fakeConn = new FakeDbConnection();

        var state = ContextTransactionState.For(db);
        state.MarkStartedOrUsed(fakeTx);
        state.MarkCommitSucceeded();
        Assert.Equal(TransactionPhase.CommitSucceeded, state.Phase);

        var startingEv = new Microsoft.EntityFrameworkCore.Diagnostics.TransactionStartingEventData(
            new Microsoft.EntityFrameworkCore.Diagnostics.EventDefinition(
                new StubLoggingOptions(),
                Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.TransactionStarting,
                Microsoft.Extensions.Logging.LogLevel.Debug,
                "TransactionStarting",
                _ => (_, _) => { }),
            (_, _) => string.Empty,
            db,
            IsolationLevel.ReadCommitted,
            Guid.NewGuid(),
            Guid.NewGuid(),
            async: false,
            DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(
            () => guard.TransactionStarting(fakeConn, startingEv, default));
        Assert.Contains("CommitSucceeded", ex.Message, StringComparison.Ordinal);
    }

    private sealed class StubLoggingOptions : Microsoft.EntityFrameworkCore.Diagnostics.ILoggingOptions
    {
        public bool IsSensitiveDataLoggingEnabled => false;
        public bool IsSensitiveDataLoggingWarned { get; set; }
        public bool DetailedErrorsEnabled => false;
        public Microsoft.EntityFrameworkCore.Diagnostics.WarningsConfiguration WarningsConfiguration { get; } = new();
        public bool ShouldWarnForStringEnumValueInJson(Type enumType) => false;
        public void Initialize(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions options) { }
        public void Validate(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions options) { }
    }

    private sealed class FakeDbConnection : DbConnection
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "fake";
        public override string DataSource => "fake";
        public override string ServerVersion => "1.0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new FakeDbTransaction();
        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }

    private sealed class FakeDbTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection? DbConnection => null;
        public override void Commit() { }
        public override void Rollback() { }
    }
}