using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Notifications;

/// <summary>
/// PLT-209-B on real PostgreSQL: the daily digest counts only eligible notifications, leaves the
/// mandatory categories and urgent items out, and a second run on the same local day creates nothing.
/// </summary>
public sealed class NotificationDigestPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("4e111111-1111-7111-8111-111111111111");
    private static readonly Guid User = Guid.Parse("4e222222-2222-7222-8222-222222222222");

    [PostgresFact]
    public async Task D01_OneDigestPerUserPerDay_WithOnlyEligibleItems()
    {
        await SeedAsync();
        var localDate = new DateOnly(2026, 12, 13);

        var first = await Service().RunAsync(Tenant, localDate);
        var second = await Service().RunAsync(Tenant, localDate);

        Assert.Equal(1, first);
        Assert.Equal(0, second);

        var digests = await DigestRowsAsync();
        var digest = Assert.Single(digests);
        Assert.Equal("3", digest.Count);
    }

    [PostgresFact]
    public async Task D02_AUserWithNoDailyPreference_getsNoDigest()
    {
        var user = Guid.CreateVersion7();
        await SeedAsync(withDailyPreference: false, user: user);

        var sent = await Service().RunAsync(Tenant, new DateOnly(2026, 12, 14));

        Assert.Equal(0, sent);
        Assert.Empty(await DigestRowsAsync(user));
    }

    // ---------- helpers ----------

    private NotificationDigestService Service()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();

        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(TenantId.From(Tenant));
        var sender = new PostgresNotificationService(
            configuration, tenantContext,
            new FakeNotificationRecipientResolver(), new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        return new NotificationDigestService(configuration, sender, tenantContext);
    }

    private async Task SeedAsync(bool withDailyPreference = true, Guid? user = null)
    {
        var recipient = user ?? User;
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();

        // Three eligible items: normal priority, category cost, unread, inside 24 hours.
        await InsertNotificationAsync(connection, recipient, "cost.budget_approved", "budget", "normal");
        await InsertNotificationAsync(connection, recipient, "cost.budget_revised", "budget", "normal");
        await InsertNotificationAsync(connection, recipient, "file.available", "file", "normal");

        // Not eligible: mandatory category, urgent priority, already read.
        await InsertNotificationAsync(connection, recipient, "approval.requested", "approval", "normal");
        await InsertNotificationAsync(connection, recipient, "cash.shortfall_detected", "cashflow", "high");
        await InsertNotificationAsync(connection, recipient, "file.available", "file", "normal", isRead: true);

        if (!withDailyPreference)
        {
            return;
        }

        foreach (var category in new[] { "budget", "file", "approval", "cashflow", "cost" })
        {
            await using var preference = connection.CreateCommand();
            preference.CommandText = """
                INSERT INTO platform.notification_preferences
                    (id, tenant_id, user_id, category, channel, enabled, digest_mode, updated_at)
                VALUES (gen_random_uuid(), @tenantId, @userId, @category, 'in_app', true, 'daily', now());
                """;
            preference.Parameters.AddWithValue("tenantId", Tenant);
            preference.Parameters.AddWithValue("userId", recipient);
            preference.Parameters.AddWithValue("category", category);
            await preference.ExecuteNonQueryAsync();
        }
    }

    private static async Task InsertNotificationAsync(
        NpgsqlConnection connection,
        Guid recipient,
        string templateCode,
        string category,
        string priority,
        bool isRead = false)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.notifications
                (id, tenant_id, intent_id, recipient_id, template_code, category, title, body,
                 priority, read_at, created_at)
            VALUES
                (gen_random_uuid(), @tenantId, gen_random_uuid(), @userId, @templateCode, @category,
                 'title', 'body', @priority, @readAt, now());
            """;
        command.Parameters.AddWithValue("tenantId", Tenant);
        command.Parameters.AddWithValue("userId", recipient);
        command.Parameters.AddWithValue("templateCode", templateCode);
        command.Parameters.AddWithValue("category", category);
        command.Parameters.AddWithValue("priority", priority);
        command.Parameters.AddWithValue("readAt", isRead ? TimeProvider.System.GetUtcNow() : DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<IReadOnlyList<(Guid Id, string Count)>> DigestRowsAsync(Guid? user = null)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, params->>'count'
            FROM platform.notifications
            WHERE tenant_id = @tenantId AND template_code = 'digest.daily'
              AND (@userId::uuid IS NULL OR recipient_id = @userId);
            """;
        command.Parameters.AddWithValue("tenantId", Tenant);
        command.Parameters.AddWithValue("userId", (object?)user ?? DBNull.Value);

        var rows = new List<(Guid, string)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return rows;
    }
}
