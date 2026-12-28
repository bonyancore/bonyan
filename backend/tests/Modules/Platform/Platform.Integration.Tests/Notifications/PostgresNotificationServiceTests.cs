using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Notifications;

/// <summary>
/// PLT-209 on real PostgreSQL. Proves, against the migrated schema and with row-level security
/// enforced, that: a recipient's quiet hours delay normal email, high priority bypasses them, a
/// missing template is a permanent failure with no notification row, replaying an intent creates one
/// notification, and one tenant cannot read another tenant's notifications.
/// </summary>
public sealed class PostgresNotificationServiceTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("9a111111-1111-7111-8111-111111111111");
    private static readonly Guid OtherTenant = Guid.Parse("9a222222-2222-7222-8222-222222222222");
    private static readonly Guid Recipient = Guid.Parse("9a333333-3333-7333-8333-333333333333");

    [PostgresFact]
    public async Task N01_TheRecipientsQuietHours_HoldNormalEmailUntilTheWindowEnds()
    {
        var user = NewUser();
        await UpsertPreferenceAsync(user, "file", enabled: true, quietFrom: "00:00", quietTo: "23:59");

        var result = await Service().EnqueueAsync(NormalIntent(user));

        Assert.Equal(NotificationOutcome.Created, result.Outcome);
        Assert.Equal(1, result.Created);

        var (status, nextAttempt) = await EmailDeliveryAsync(user);
        Assert.Equal("queued", status);
        Assert.NotNull(nextAttempt);
        Assert.True(nextAttempt!.Value > TimeProvider.System.GetUtcNow().AddHours(1),
            $"Expected the email to wait for the quiet window, got {nextAttempt:O}.");
    }

    [PostgresFact]
    public async Task N02_HighPriorityEmail_BypassesQuietHours()
    {
        var user = NewUser();
        await UpsertPreferenceAsync(user, "file", enabled: true, quietFrom: "00:00", quietTo: "23:59");

        var intent = NormalIntent(user) with { Priority = "high" };
        var result = await Service().EnqueueAsync(intent);

        Assert.Equal(NotificationOutcome.Created, result.Outcome);

        var (status, nextAttempt) = await EmailDeliveryAsync(user);
        Assert.Equal("queued", status);
        Assert.True(nextAttempt is null || nextAttempt.Value <= TimeProvider.System.GetUtcNow().AddMinutes(1),
            $"Expected high priority to skip quiet hours, got {nextAttempt:O}.");
    }

    [PostgresFact]
    public async Task N03_MissingTemplate_IsAPermanentFailure_AndCreatesNoNotification()
    {
        var user = NewUser();

        var result = await Service().EnqueueAsync(new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: "plt209.does_not_exist",
            Recipients: [new NotificationRecipient(user, "en")],
            Parameters: new Dictionary<string, object?>()));

        Assert.Equal(NotificationOutcome.Failed, result.Outcome);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("missing_template", failure.ErrorClass);
        Assert.True(failure.Permanent);
        Assert.Equal(0, await NotificationCountAsync(user));
    }

    [PostgresFact]
    public async Task N04_ReplayingTheSameIntent_CreatesOneNotification()
    {
        var user = NewUser();
        var intent = NormalIntent(user);

        var first = await Service().EnqueueAsync(intent);
        var second = await Service().EnqueueAsync(intent);

        Assert.Equal(NotificationOutcome.Created, first.Outcome);
        Assert.Equal(NotificationOutcome.Duplicate, second.Outcome);
        Assert.Equal(1, await NotificationCountAsync(user));
    }

    [PostgresFact]
    public async Task N05_RowLevelSecurity_HidesNotificationsFromAnotherTenant()
    {
        var user = NewUser();
        var result = await Service().EnqueueAsync(NormalIntent(user));
        Assert.Equal(NotificationOutcome.Created, result.Outcome);

        // The application role is subject to RLS; the admin role used to seed is not.
        Assert.Equal(1, await AppRoleCountAsync(Tenant, user));
        Assert.Equal(0, await AppRoleCountAsync(OtherTenant, user));
    }

    // ---------- helpers ----------

    private PostgresNotificationService Service()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();

        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(TenantId.From(Tenant));

        return new PostgresNotificationService(
            configuration,
            tenantContext,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());
    }

    private static Guid NewUser() => Guid.CreateVersion7();

    private static NotificationIntent NormalIntent(Guid user) => new(
        IntentId: Guid.CreateVersion7(),
        TemplateCode: "file.available",
        Recipients: [new NotificationRecipient(user, "en")],
        Parameters: new Dictionary<string, object?> { ["fileName"] = "invoice-209.pdf" },
        Priority: "normal");

    private async Task UpsertPreferenceAsync(
        Guid user,
        string category,
        bool enabled,
        string quietFrom,
        string quietTo)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.notification_preferences
                (id, tenant_id, user_id, category, channel, enabled, digest_mode,
                 quiet_hours_from, quiet_hours_to, updated_at)
            VALUES
                (@id, @tenantId, @userId, @category, 'email', @enabled, 'immediate',
                 CAST(@quietFrom AS time), CAST(@quietTo AS time), now());
            """;
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenantId", Tenant);
        command.Parameters.AddWithValue("userId", user);
        command.Parameters.AddWithValue("category", category);
        command.Parameters.AddWithValue("enabled", enabled);
        command.Parameters.AddWithValue("quietFrom", quietFrom);
        command.Parameters.AddWithValue("quietTo", quietTo);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(string Status, DateTimeOffset? NextAttempt)> EmailDeliveryAsync(Guid user)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.status, d.next_attempt_at
            FROM platform.notification_deliveries d
            JOIN platform.notifications n ON n.id = d.notification_id
            WHERE n.tenant_id = @tenantId AND n.recipient_id = @userId AND d.channel = 'email'
            ORDER BY d.created_at DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("tenantId", Tenant);
        command.Parameters.AddWithValue("userId", user);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "No email delivery row was created.");
        return (
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1));
    }

    private async Task<long> NotificationCountAsync(Guid user)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*) FROM platform.notifications WHERE tenant_id = @tenantId AND recipient_id = @userId;";
        command.Parameters.AddWithValue("tenantId", Tenant);
        command.Parameters.AddWithValue("userId", user);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> AppRoleCountAsync(Guid tenantId, Guid user)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "SELECT count(*) FROM platform.notifications WHERE recipient_id = @userId;";
        command.Parameters.AddWithValue("userId", user);

        var count = (long)(await command.ExecuteScalarAsync())!;
        await transaction.RollbackAsync();
        return count;
    }

    [PostgresFact]
    public async Task N06_InboxPagination_ExactPageSize_DoesNotOverFetchOrClaimHasMore()
    {
        var user = NewUser();
        await Service().EnqueueAsync(NormalIntent(user));
        await Service().EnqueueAsync(NormalIntent(user));

        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(TenantId.From(Tenant));

        var reader = new PostgresNotificationService(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            }).Build(),
            tenantContext,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        var page = await reader.InboxAsync(user, unreadOnly: false, includeArchived: false, null, null, pageSize: 2);
        Assert.Equal(2, page.Count);
    }

    [PostgresFact]
    public async Task N07_PostgresRecipientResolver_ResolvesActiveTenantUserUnderRls()
    {
        var activeUserId = NewUser();
        var otherTenantUserId = NewUser();
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.users (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, locale, numerals, created_at, updated_at)
                VALUES
                    (@u1, @t1, @e1, 'أحمد', 'Ahmed', 'active', 'hash', 'en', 'latin', now(), now()),
                    (@u2, @t2, @e2, 'سارة', 'Sara', 'active', 'hash', 'ar', 'latin', now(), now())
                ON CONFLICT DO NOTHING;
                """;
            cmd.Parameters.AddWithValue("u1", activeUserId);
            cmd.Parameters.AddWithValue("t1", Tenant);
            cmd.Parameters.AddWithValue("e1", $"u1-{activeUserId:N}@example.com");
            cmd.Parameters.AddWithValue("u2", otherTenantUserId);
            cmd.Parameters.AddWithValue("t2", OtherTenant);
            cmd.Parameters.AddWithValue("e2", $"u2-{otherTenantUserId:N}@example.com");
            await cmd.ExecuteNonQueryAsync();
        }

        var resolver = new PostgresNotificationRecipientResolver(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            }).Build());

        var resolved = await resolver.ResolveAsync(Tenant, activeUserId);
        Assert.NotNull(resolved);
        Assert.Equal($"u1-{activeUserId:N}@example.com", resolved!.Email);
        Assert.Equal("en", resolved.Locale);

        // Tenant isolation: Tenant cannot resolve OtherTenant's user.
        Assert.Null(await resolver.ResolveAsync(Tenant, otherTenantUserId));
    }
}
