using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.RateLimiting;

/// <summary>
/// PLT-233 on real PostgreSQL: proves the read-only owner lookup works through the
/// RLS-enforced application role, uses only the minimized SECURITY DEFINER function,
/// recognizes every token state, and leaves the token row unchanged.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class RefreshTokenOwnerLookupPostgresTests(PlatformPostgresFixture fixture)
{
    private const string AppPassword = "app_dev_pw";

    [PostgresFact]
    public async Task Lookup_RecognizesActiveExpiredRevokedAndRotatedTokens()
    {
        if (!fixture.Enabled)
        {
            return;
        }

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await SeedTenantAndUserAsync(tenantId, userId);

        var activeHash = await InsertTokenAsync(tenantId, userId, expired: false, revoked: false, rotated: false);
        var expiredHash = await InsertTokenAsync(tenantId, userId, expired: true, revoked: false, rotated: false);
        var revokedHash = await InsertTokenAsync(tenantId, userId, expired: false, revoked: true, rotated: false);
        var rotatedHash = await InsertTokenAsync(tenantId, userId, expired: false, revoked: false, rotated: true);

        var lookup = CreateLookup();

        foreach (var hash in new[] { activeHash, expiredHash, revokedHash, rotatedHash })
        {
            var owner = await lookup.FindOwnerAsync(hash);
            Assert.NotNull(owner);
            Assert.Equal(tenantId, owner!.TenantId);
            Assert.Equal(userId, owner.UserId);
        }

        Assert.Null(await lookup.FindOwnerAsync("no-such-token-hash"));
    }

    [PostgresFact]
    public async Task Lookup_IsReadOnly_AndDoesNotChangeTokenState()
    {
        if (!fixture.Enabled)
        {
            return;
        }

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await SeedTenantAndUserAsync(tenantId, userId);
        var hash = await InsertTokenAsync(tenantId, userId, expired: false, revoked: false, rotated: false);

        var lookup = CreateLookup();
        var owner = await lookup.FindOwnerAsync(hash);
        Assert.NotNull(owner);

        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT rotated_at IS NULL, revoked_at IS NULL, expires_at > now()
            FROM platform.refresh_tokens
            WHERE token_hash = @hash;
            """;
        command.Parameters.AddWithValue("hash", hash);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.True(reader.GetBoolean(0));
        Assert.True(reader.GetBoolean(1));
        Assert.True(reader.GetBoolean(2));
    }

    private RefreshTokenOwnerLookup CreateLookup()
    {
        var appConnectionString = new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString)
        {
            Username = "app",
            Password = Environment.GetEnvironmentVariable("COST_PG_APP_PASSWORD") ?? AppPassword
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                appConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var dbContext = new PlatformDbContext(options, new SettableTenantContext());
        return new RefreshTokenOwnerLookup(dbContext);
    }

    private async Task SeedTenantAndUserAsync(Guid tenantId, Guid userId)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();

        await using (var tenant = connection.CreateCommand())
        {
            tenant.CommandText = """
                INSERT INTO platform.tenants
                    (id, code, name_en, status, plan_code, base_currency, time_zone, default_locale, country_code, permissions_version)
                VALUES
                    (@id, @code, 'PLT233 Tenant', 'active', 'starter', 'EGP', 'Africa/Cairo', 'en', 'EG', 1);
                """;
            tenant.Parameters.AddWithValue("id", tenantId);
            tenant.Parameters.AddWithValue("code", "plt233-" + tenantId.ToString("N")[..12]);
            await tenant.ExecuteNonQueryAsync();
        }

        await using (var user = connection.CreateCommand())
        {
            user.CommandText = """
                INSERT INTO platform.users
                    (id, tenant_id, email, status, password_hash)
                VALUES
                    (@id, @tenantId, @email, 'active', 'not-a-real-hash');
                """;
            user.Parameters.AddWithValue("id", userId);
            user.Parameters.AddWithValue("tenantId", tenantId);
            user.Parameters.AddWithValue("email", $"plt233-{userId:N}@example.com");
            await user.ExecuteNonQueryAsync();
        }
    }

    private async Task<string> InsertTokenAsync(
        Guid tenantId,
        Guid userId,
        bool expired,
        bool revoked,
        bool rotated)
    {
        var tokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.refresh_tokens
                (id, tenant_id, user_id, family_id, token_hash, client_kind,
                 issued_at, expires_at, rotated_at, revoked_at, revoke_reason)
            VALUES
                (@id, @tenantId, @userId, @familyId, @hash, 'web',
                 now() - interval '1 day',
                 CASE WHEN @expired THEN now() - interval '1 hour' ELSE now() + interval '30 days' END,
                 CASE WHEN @rotated THEN now() - interval '30 minutes' ELSE NULL END,
                 CASE WHEN @revoked THEN now() - interval '30 minutes' ELSE NULL END,
                 CASE WHEN @revoked THEN 'logout' ELSE NULL END);
            """;
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("userId", userId);
        command.Parameters.AddWithValue("familyId", Guid.NewGuid());
        command.Parameters.AddWithValue("hash", tokenHash);
        command.Parameters.AddWithValue("expired", expired);
        command.Parameters.AddWithValue("revoked", revoked);
        command.Parameters.AddWithValue("rotated", rotated);
        await command.ExecuteNonQueryAsync();
        return tokenHash;
    }
}
