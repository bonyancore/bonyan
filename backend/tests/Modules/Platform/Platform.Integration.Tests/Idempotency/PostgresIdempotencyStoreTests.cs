using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Idempotency;
using Construction.Web.Idempotency;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Idempotency;

/// <summary>
/// PLT-205 on real PostgreSQL: <c>platform.idempotency_keys</c> is the only place where "exactly one
/// concurrent claimant wins" can be proven — the claim is an <c>INSERT ... ON CONFLICT DO UPDATE
/// WHERE expires_at &lt; now()</c>, which needs a real unique index and real concurrent transactions.
/// The store is exercised through the application role so row-level security is enforced, not bypassed.
/// </summary>
public sealed class PostgresIdempotencyStoreTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-7111-8111-111111111111");
    private static readonly Guid OtherTenant = Guid.Parse("33333333-3333-7333-8333-333333333333");
    private static readonly Guid Principal = Guid.Parse("22222222-2222-7222-8222-222222222222");
    private static readonly byte[] HashA = "hash-a"u8.ToArray();
    private static readonly byte[] HashB = "hash-b"u8.ToArray();

    // ---------- claim ----------

    [PostgresFact]
    public async Task I01_ConcurrentClaimsForTheSameKey_ProduceExactlyOneOwner()
    {
        var scope = Scope("concurrent-claim-key");

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Task.Run(() => Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)))));

        Assert.Equal(1, results.Count(r => r));
        var record = await Store().FindAsync(scope);
        Assert.NotNull(record);
        Assert.Equal("in_progress", record!.Status);
    }

    [PostgresFact]
    public async Task I02_AnExistingClaim_KeepsItsOriginalHash_SoAMismatchIsVisible()
    {
        var scope = Scope("hash-mismatch-key");

        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));
        Assert.False(await Store().TryClaimAsync(scope, HashB, TimeSpan.FromMinutes(5)));

        var record = await Store().FindAsync(scope);
        Assert.NotNull(record);
        Assert.Equal(HashA, record!.RequestHash);
    }

    [PostgresFact]
    public async Task I03_AnExpiredClaim_IsTakenOverByANewClaim()
    {
        var scope = Scope("expired-claim-key");

        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromSeconds(1)));
        await ExpireAsync(Tenant, Principal, scope.Key);

        Assert.True(await Store().TryClaimAsync(scope, HashB, TimeSpan.FromMinutes(5)));

        var record = await Store().FindAsync(scope);
        Assert.Equal(HashB, record!.RequestHash);
        Assert.Equal("in_progress", record.Status);
    }

    [PostgresFact]
    public async Task I04_TakeOver_OnlyStealsAStaleInProgressClaim()
    {
        var scope = Scope("takeover-claim-key");
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(10)));

        // Fresh claim: nothing to steal.
        Assert.False(await Store().TryTakeOverAsync(scope, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)));

        await AgeClaimAsync(scope.Key, seconds: 120);
        Assert.True(await Store().TryTakeOverAsync(scope, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)));

        // A completed record is never stolen, however old it looks.
        await Store().CompleteAsync(scope, 201, "application/json", "{}"u8.ToArray(), Headers(), false);
        await AgeClaimAsync(scope.Key, seconds: 600);
        Assert.False(await Store().TryTakeOverAsync(scope, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)));
    }

    // ---------- complete / replay ----------

    [PostgresFact]
    public async Task I05_Complete_StoresTheResponseThatReplayReadsBack()
    {
        var scope = Scope("complete-replay-key");
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));

        var body = "{\"id\":\"01a254ad\"}"u8.ToArray();
        await Store().CompleteAsync(scope, 201, "application/json", body, Headers(), tooLarge: false);

        var record = await Store().FindAsync(scope);
        Assert.NotNull(record);
        Assert.Equal("completed", record!.Status);
        Assert.Equal(201, record.ResponseStatus);
        Assert.Equal(body, record.ResponseBody);
        Assert.Equal("application/json", record.ContentType);
        Assert.False(record.ReplayTooLarge);
    }

    // ---------- failure, rollback and recovery ----------

    [PostgresFact]
    public async Task I06_ReleaseOnFailure_RemovesOnlyAnInProgressClaim()
    {
        var scope = Scope("release-after-500-key");
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));

        // The handler threw, so the middleware releases the claim and the client may retry.
        await Store().ReleaseAsync(scope);
        Assert.Null(await Store().FindAsync(scope));
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));

        // A completed key is a replayable result, not something a release may delete.
        await Store().CompleteAsync(scope, 200, "application/json", "{}"u8.ToArray(), Headers(), false);
        await Store().ReleaseAsync(scope);
        Assert.NotNull(await Store().FindAsync(scope));
    }

    [PostgresFact]
    public async Task I07_AnUncommittedClaim_LeavesNoRowBehind()
    {
        var scope = Scope("rollback-claim-key");

        await using (var connection = new NpgsqlConnection(fixture.AppConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            await using (var setTenant = connection.CreateCommand())
            {
                setTenant.Transaction = transaction;
                setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, true);";
                setTenant.Parameters.AddWithValue("tenant", Tenant.ToString());
                await setTenant.ExecuteNonQueryAsync();
            }

            await using (var insert = connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO platform.idempotency_keys
                        (id, tenant_id, created_at, principal_type, principal_id, idem_key,
                         http_method, path_template, request_hash, status, expires_at)
                    VALUES (gen_random_uuid(), @tenant, now(), 'user', @principal, @key,
                            'POST', '/api/v1/test', @hash, 'in_progress', now() + interval '5 minutes');
                    """;
                insert.Parameters.AddWithValue("tenant", Tenant);
                insert.Parameters.AddWithValue("principal", Principal);
                insert.Parameters.AddWithValue("key", scope.Key);
                insert.Parameters.AddWithValue("hash", HashA);
                await insert.ExecuteNonQueryAsync();
            }

            await transaction.RollbackAsync();
        }

        Assert.Null(await Store().FindAsync(scope));
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));
    }

    [PostgresFact]
    public async Task I08_AnAbandonedClaim_RecoversThroughExpiryThenTakeOver()
    {
        var scope = Scope("abandoned-claim-key");
        Assert.True(await Store().TryClaimAsync(scope, HashA, TimeSpan.FromMinutes(5)));

        // The process died mid-flight: no complete, no release.
        await AgeClaimAsync(scope.Key, seconds: 120);

        Assert.True(await Store().TryTakeOverAsync(scope, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5)));
        var record = await Store().FindAsync(scope);
        Assert.Equal("in_progress", record!.Status);
        Assert.True(record.ExpiresAt > record.CreatedAt);
    }

    // ---------- expiry and isolation ----------

    [PostgresFact]
    public async Task I09_PurgeExpired_DeletesOnlyThisTenantsExpiredRows()
    {
        var context = new SettableTenantContext();
        using var tenantScope = context.BeginScope(TenantId.From(Tenant));

        var expired = Scope("purge-expired-key");
        var live = Scope("purge-live-key");
        var otherTenant = Scope("purge-other-tenant-key", OtherTenant);
        var otherPrincipal = Scope("purge-other-principal-key", Tenant, Guid.NewGuid());

        Assert.True(await Store(context).TryClaimAsync(expired, HashA, TimeSpan.FromSeconds(1)));
        Assert.True(await Store(context).TryClaimAsync(live, HashA, TimeSpan.FromMinutes(30)));
        Assert.True(await Store().TryClaimAsync(otherTenant, HashA, TimeSpan.FromSeconds(1)));
        Assert.True(await Store().TryClaimAsync(otherPrincipal, HashA, TimeSpan.FromSeconds(1)));

        await ExpireAsync(Tenant, Principal, expired.Key);
        await ExpireAsync(OtherTenant, Principal, otherTenant.Key);
        await ExpireAsync(Tenant, otherPrincipal.PrincipalId, otherPrincipal.Key);

        var removed = await Store(context).PurgeExpiredAsync(100);

        // Housekeeping is tenant-wide (the query is scoped by tenant, not by principal), so both
        // expired rows of this tenant go and nothing else does.
        Assert.Equal(2, removed);
        Assert.Null(await Store().FindAsync(expired));
        Assert.Null(await Store().FindAsync(otherPrincipal));
        Assert.NotNull(await Store().FindAsync(live));
        Assert.NotNull(await Store().FindAsync(otherTenant));
    }

    [PostgresFact]
    public async Task I10_TheSameKeyInTwoTenants_IsTwoIndependentClaims()
    {
        var tenantA = Scope("shared-key-across-tenants");
        var tenantB = Scope("shared-key-across-tenants", OtherTenant);

        Assert.True(await Store().TryClaimAsync(tenantA, HashA, TimeSpan.FromMinutes(5)));
        Assert.True(await Store().TryClaimAsync(tenantB, HashB, TimeSpan.FromMinutes(5)));

        var recordA = await Store().FindAsync(tenantA);
        var recordB = await Store().FindAsync(tenantB);

        Assert.Equal(HashA, recordA!.RequestHash);
        Assert.Equal(HashB, recordB!.RequestHash);

        await Store().CompleteAsync(tenantA, 201, "application/json", "[]"u8.ToArray(), Headers(), false);

        var reloadedB = await Store().FindAsync(tenantB);
        Assert.Equal("in_progress", reloadedB!.Status);
        Assert.Null(reloadedB.ResponseBody);
    }

    // ---------- helpers ----------

    private static IdempotencyScope Scope(string key, Guid? tenant = null, Guid? principal = null) =>
        new(tenant ?? Tenant, principal ?? Principal, key, "POST", "/api/v1/test");

    private static Dictionary<string, string> Headers() =>
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = "application/json",
            ["ETag"] = "\"1\""
        };

    private PostgresIdempotencyStore Store(SettableTenantContext? context = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        context ??= new SettableTenantContext();
        if (!context.HasTenant)
        {
            context.SetTenant(TenantId.From(Tenant));
        }

        return new PostgresIdempotencyStore(configuration, context);
    }

    private Task ExpireAsync(Guid tenant, Guid principal, string key) =>
        ExecuteAsync(
            "UPDATE platform.idempotency_keys SET expires_at = now() - interval '1 second' " +
            "WHERE tenant_id = @tenant AND principal_id = @principal AND idem_key = @key;",
            ("tenant", tenant),
            ("principal", principal),
            ("key", key));

    private Task AgeClaimAsync(string key, int seconds) =>
        ExecuteAsync(
            "UPDATE platform.idempotency_keys SET created_at = now() - (@seconds * interval '1 second') " +
            "WHERE idem_key = @key;",
            ("seconds", seconds),
            ("key", key));

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }
}
