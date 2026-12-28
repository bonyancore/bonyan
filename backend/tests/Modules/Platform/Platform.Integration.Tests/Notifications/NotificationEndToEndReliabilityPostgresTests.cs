using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Notifications;

/// <summary>
/// End-to-end PostgreSQL tests proving cross-process LISTEN/NOTIFY fan-out, project-scoped
/// audience + read-time inbox isolation, immutable versioned template edits with audit logging,
/// and atomic bulk quiet-hours updates.
/// </summary>
public sealed class NotificationEndToEndReliabilityPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private IConfiguration AdminConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();

    private IConfiguration AppConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

    [PostgresFact]
    public async Task Backplane_WorkerPublisher_ReachesMultipleSeparateApiListeners()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();

        await using var workerPublisher = new PostgresNotificationBackplane(
            fixture.AdminConnectionString,
            NullLogger<PostgresNotificationBackplane>.Instance,
            enableListener: false);

        await using var apiA = new PostgresNotificationBackplane(
            fixture.AdminConnectionString,
            NullLogger<PostgresNotificationBackplane>.Instance,
            enableListener: true);

        await using var apiB = new PostgresNotificationBackplane(
            fixture.AdminConnectionString,
            NullLogger<PostgresNotificationBackplane>.Instance,
            enableListener: true);

        await apiA.StartAsync(CancellationToken.None);
        await apiB.StartAsync(CancellationToken.None);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var gotA = new TaskCompletionSource<NotificationPing>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gotB = new TaskCompletionSource<NotificationPing>(TaskCreationOptions.RunContinuationsAsynchronously);

        var subA = Task.Run(async () =>
        {
            await foreach (var ping in apiA.Subscribe(tenantId, userId, cts.Token))
            {
                gotA.TrySetResult(ping);
                break;
            }
        });
        var subB = Task.Run(async () =>
        {
            await foreach (var ping in apiB.Subscribe(tenantId, userId, cts.Token))
            {
                gotB.TrySetResult(ping);
                break;
            }
        });

        // Wait deterministically for both dedicated PostgreSQL LISTEN connections.
        await Task.WhenAll(
            apiA.WaitUntilListeningAsync(cts.Token),
            apiB.WaitUntilListeningAsync(cts.Token));

        var spinDeadline = System.Diagnostics.Stopwatch.GetTimestamp();
        while ((apiA.ActiveSubscriberCount == 0 || apiB.ActiveSubscriberCount == 0) &&
               System.Diagnostics.Stopwatch.GetElapsedTime(spinDeadline) < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(10, cts.Token);
        }

        await workerPublisher.PublishAsync(tenantId, userId, new NotificationPing(FixedNow), cts.Token);

        var receivedA = await gotA.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var receivedB = await gotB.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(FixedNow, receivedA.At);
        Assert.Equal(FixedNow, receivedB.At);

        await Task.WhenAll(subA, subB);
        await apiA.StopAsync(CancellationToken.None);
        await apiB.StopAsync(CancellationToken.None);
    }

    [PostgresFact]
    public async Task ProjectScopedAudienceAndInbox_RespectMembershipAndRevocation()
    {
        var tenantId = Guid.CreateVersion7();
        var projectId = Guid.CreateVersion7();
        var member = Guid.CreateVersion7();
        var nonMember = Guid.CreateVersion7();
        var viewAllUser = Guid.CreateVersion7();
        var permCode = "cost.budget.view";

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await SeedUserWithRoleAsync(conn, tenantId, member, "member_role", permCode);
            await SeedUserWithRoleAsync(conn, tenantId, nonMember, "nonmember_role", permCode);
            await SeedUserWithRoleAsync(conn, tenantId, viewAllUser, "viewall_role", permCode, "platform.project.view_all");

            await using var addPm = conn.CreateCommand();
            addPm.CommandText = """
                INSERT INTO platform.project_members (id, tenant_id, project_id, user_id, role_codes, limits, added_by, added_at, created_at, updated_at)
                VALUES (@id, @tenantId, @projectId, @userId, '{}'::text[], '{}'::jsonb, @userId, now(), now(), now());
                """;
            addPm.Parameters.AddWithValue("id", Guid.CreateVersion7());
            addPm.Parameters.AddWithValue("tenantId", tenantId);
            addPm.Parameters.AddWithValue("projectId", projectId);
            addPm.Parameters.AddWithValue("userId", member);
            await addPm.ExecuteNonQueryAsync();
        }

        var resolver = new PostgresNotificationAudienceResolver(AdminConfig());
        var resolved = await resolver.ResolveUsersWithPermissionAsync(tenantId, permCode, projectId);
        Assert.Contains(member, resolved);
        Assert.Contains(viewAllUser, resolved);
        Assert.DoesNotContain(nonMember, resolved);

        // Seed a project notification for `member`, verify visible, then end membership and verify hidden at read time.
        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var svc = new PostgresNotificationService(
            AdminConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        var enq = await svc.EnqueueAsync(new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: "file.available",
            Recipients: [new NotificationRecipient(member, "en")],
            Parameters: new Dictionary<string, object?> { ["fileName"] = "secret-project-plan.pdf" },
            ProjectId: projectId));
        Assert.Equal(1, enq.Created);

        Assert.Single(await svc.InboxAsync(member, unreadOnly: false, includeArchived: false, null, null, 20));
        Assert.Equal(1, await svc.UnreadCountAsync(member));

        // Revoke project membership by setting ended_on to yesterday.
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var revoke = conn.CreateCommand();
            revoke.CommandText = """
                UPDATE platform.project_members
                SET ended_on = current_date - 1
                WHERE tenant_id = @tenantId AND project_id = @projectId AND user_id = @userId;
                """;
            revoke.Parameters.AddWithValue("tenantId", tenantId);
            revoke.Parameters.AddWithValue("projectId", projectId);
            revoke.Parameters.AddWithValue("userId", member);
            await revoke.ExecuteNonQueryAsync();
        }

        Assert.Empty(await svc.InboxAsync(member, unreadOnly: false, includeArchived: false, null, null, 20));
        Assert.Equal(0, await svc.UnreadCountAsync(member));
    }

    [PostgresFact]
    public async Task UpdateTemplate_CreatesImmutableVersion_RetiresPrevious_AndWritesAudit()
    {
        var tenantId = Guid.CreateVersion7();
        var originalId = Guid.CreateVersion7();
        const string code = "file.available";

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var insert = conn.CreateCommand();
            insert.CommandText = """
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory, created_at)
                VALUES
                    (@id, @tenantId, @code, 'en', 'in_app', 1, 'active', 'Ready {{fileName}}', 'File {{fileName}} is ready', 'file', false, now());
                """;
            insert.Parameters.AddWithValue("id", originalId);
            insert.Parameters.AddWithValue("tenantId", tenantId);
            insert.Parameters.AddWithValue("code", code);
            await insert.ExecuteNonQueryAsync();
        }

        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var auditLog = new PostgresAuditLog();
        var svc = new PostgresNotificationService(
            AdminConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster(),
            auditLog: auditLog);

        // Unknown placeholder rejected
        var badPlaceholder = await svc.UpdateTemplateAsync(
            originalId,
            new UpdateNotificationTemplateRequest("Hello {{unknown}}", "Body {{fileName}}", "active"));
        Assert.True(badPlaceholder.IsFailure);

        // Valid edit creates v2 and retires v1
        var v2 = await svc.UpdateTemplateAsync(
            originalId,
            new UpdateNotificationTemplateRequest("Updated {{fileName}}", "New body {{fileName}}", "active"));
        Assert.True(v2.IsSuccess);
        Assert.Equal(2, v2.Value.Version);
        Assert.Equal("active", v2.Value.Status);
        Assert.NotEqual(originalId, v2.Value.Id);

        // Original v1 is preserved and retired; cannot jump retired -> active directly
        var invalidTransition = await svc.UpdateTemplateAsync(
            originalId,
            new UpdateNotificationTemplateRequest("Ready {{fileName}}", "Body {{fileName}}", "active"));
        Assert.True(invalidTransition.IsFailure);
        Assert.Equal("platform.notification_template_invalid_transition", invalidTransition.Error.Code);

        // Retiring v2 leaves zero active versions for this tenant/code/locale/channel scope
        var retired = await svc.UpdateTemplateAsync(
            v2.Value.Id,
            new UpdateNotificationTemplateRequest("Updated {{fileName}}", "New body {{fileName}}", "retired"));
        Assert.True(retired.IsSuccess);
        Assert.Equal("retired", retired.Value.Status);

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var activeCount = conn.CreateCommand();
            activeCount.CommandText = """
                SELECT COUNT(*) FROM platform.notification_templates
                WHERE tenant_id = @tenantId AND code = @code AND locale = 'en' AND channel = 'in_app' AND status = 'active';
                """;
            activeCount.Parameters.AddWithValue("tenantId", tenantId);
            activeCount.Parameters.AddWithValue("code", code);
            Assert.Equal(0L, Convert.ToInt64(await activeCount.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var checkAudit = conn.CreateCommand();
            checkAudit.CommandText = """
                SELECT COUNT(*) FROM platform.audit_log
                WHERE tenant_id = @tenantId AND entity_type = 'notification_template' AND entity_id = @entityId
                  AND action = 'notification_template.version_created';
                """;
            checkAudit.Parameters.AddWithValue("tenantId", tenantId);
            checkAudit.Parameters.AddWithValue("entityId", v2.Value.Id);
            var count = Convert.ToInt64(await checkAudit.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(1, count);
        }
    }

    [PostgresFact]
    public async Task UpdateQuietHours_IsAtomicAndPreservesChannelSettings()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var svc = new PostgresNotificationService(
            AppConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        // Seed one custom preference
        var pref = await svc.UpsertPreferenceAsync(
            userId,
            new UpdateNotificationPreferenceRequest("procurement", "email", true, "daily", null, null));
        Assert.True(pref.IsSuccess);

        // Half-specified quiet hours must fail atomically
        var invalid = await svc.UpdateQuietHoursAsync(
            userId,
            new UpdateQuietHoursRequest(new TimeOnly(22, 0), null, ["procurement", "system"]));
        Assert.True(invalid.IsFailure);

        // Valid midnight-crossing window updates all supplied categories in one transaction
        var updated = await svc.UpdateQuietHoursAsync(
            userId,
            new UpdateQuietHoursRequest(new TimeOnly(22, 0), new TimeOnly(7, 0), ["procurement", "system"]));
        Assert.True(updated.IsSuccess);

        var procEmail = updated.Value.Single(p => p.Category == "procurement" && p.Channel == "email");
        Assert.True(procEmail.Enabled);
        Assert.Equal("daily", procEmail.DigestMode);
        Assert.Equal(new TimeOnly(22, 0), procEmail.QuietHoursFrom);
        Assert.Equal(new TimeOnly(7, 0), procEmail.QuietHoursTo);
    }

    [PostgresFact]
    public async Task ReadTimeAuthorization_RevokedResourcePermission_HidesNotificationAndUnreadCount_WhileKeepingDirectNotifications()
    {
        var tenantId = Guid.CreateVersion7();
        var projectId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await SeedUserWithRoleAsync(conn, tenantId, userId, "budget_viewer", "cost.budget.view");

            await using var addPm = conn.CreateCommand();
            addPm.CommandText = """
                INSERT INTO platform.project_members (id, tenant_id, project_id, user_id, role_codes, limits, added_by, added_at, created_at, updated_at)
                VALUES (@id, @tenantId, @projectId, @userId, '{}'::text[], '{}'::jsonb, @userId, now(), now(), now());
                """;
            addPm.Parameters.AddWithValue("id", Guid.CreateVersion7());
            addPm.Parameters.AddWithValue("tenantId", tenantId);
            addPm.Parameters.AddWithValue("projectId", projectId);
            addPm.Parameters.AddWithValue("userId", userId);
            await addPm.ExecuteNonQueryAsync();
        }

        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var svc = new PostgresNotificationService(
            AdminConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        // Enqueue one resource-scoped budget notification and one direct file notification.
        await svc.EnqueueAsync(new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: "cost.budget_approved",
            Recipients: [new NotificationRecipient(userId, "en")],
            Parameters: new Dictionary<string, object?> { ["version"] = 1, ["amount"] = 1000m, ["currency"] = "EGP" },
            ProjectId: projectId));
        await svc.EnqueueAsync(new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: "file.available",
            Recipients: [new NotificationRecipient(userId, "en")],
            Parameters: new Dictionary<string, object?> { ["fileName"] = "direct.pdf" },
            ProjectId: projectId));

        Assert.Equal(2, await svc.UnreadCountAsync(userId));
        var beforeRevoke = await svc.InboxAsync(userId, false, false, null, null, 20);
        Assert.Equal(2, beforeRevoke.Count);
        var budgetNotificationId = beforeRevoke.Single(n => n.TemplateCode == "cost.budget_approved").Id;

        // Revoke cost.budget.view while keeping project membership active.
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var revokePerm = conn.CreateCommand();
            revokePerm.CommandText = """
                DELETE FROM platform.role_permissions rp
                USING platform.user_roles ur, platform.permissions p
                WHERE rp.tenant_id = @tenantId
                  AND ur.tenant_id = rp.tenant_id
                  AND ur.role_id = rp.role_id
                  AND ur.user_id = @userId
                  AND p.id = rp.permission_id
                  AND p.code = 'cost.budget.view';
                """;
            revokePerm.Parameters.AddWithValue("tenantId", tenantId);
            revokePerm.Parameters.AddWithValue("userId", userId);
            await revokePerm.ExecuteNonQueryAsync();
        }

        var visibleAfterRevoke = await svc.InboxAsync(userId, false, false, null, null, 20);
        Assert.Single(visibleAfterRevoke);
        Assert.Equal("file.available", visibleAfterRevoke[0].TemplateCode);
        Assert.Equal(1, await svc.UnreadCountAsync(userId));

        // MarkRead and archive must not modify the notification whose permission was revoked.
        var markRead = await svc.MarkReadAsync(budgetNotificationId, userId, archive: false);
        Assert.True(markRead.IsFailure);
        var archive = await svc.MarkReadAsync(budgetNotificationId, userId, archive: true);
        Assert.True(archive.IsFailure);
        Assert.False(await NotificationIsReadAsync(budgetNotificationId));

        // MarkAllRead must only mark the authorized notification read, not the revoked one.
        Assert.Equal(1, await svc.MarkAllReadAsync(userId));
        Assert.False(await NotificationIsReadAsync(budgetNotificationId));
        Assert.True(await NotificationIsReadAsync(visibleAfterRevoke[0].Id));
    }

    [PostgresFact]
    public async Task ReadTimeAuthorization_UnknownTemplateCode_IsDeniedAcrossInboxUnreadAndMutations()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var unknownId = Guid.CreateVersion7();
        var directId = Guid.CreateVersion7();
        var budgetId = Guid.CreateVersion7();

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await SeedUserWithRoleAsync(conn, tenantId, userId, "budget_viewer", "cost.budget.view");
            await InsertNotificationAsync(conn, tenantId, userId, unknownId, "unknown.unregistered_template");
            await InsertNotificationAsync(conn, tenantId, userId, directId, "file.available");
            await InsertNotificationAsync(conn, tenantId, userId, budgetId, "cost.budget_approved");
        }

        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var svc = new PostgresNotificationService(
            AdminConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        var inbox = await svc.InboxAsync(userId, unreadOnly: false, includeArchived: false, null, null, 20);
        Assert.Equal(2, inbox.Count);
        Assert.DoesNotContain(inbox, n => n.Id == unknownId);
        Assert.Contains(inbox, n => n.Id == directId);
        Assert.Contains(inbox, n => n.Id == budgetId);

        var unreadInbox = await svc.InboxAsync(userId, unreadOnly: true, includeArchived: false, null, null, 20);
        Assert.Equal(2, unreadInbox.Count);
        Assert.Equal(unreadInbox.Count, await svc.UnreadCountAsync(userId));

        var markRead = await svc.MarkReadAsync(unknownId, userId, archive: false);
        Assert.True(markRead.IsFailure);
        var archive = await svc.MarkReadAsync(unknownId, userId, archive: true);
        Assert.True(archive.IsFailure);
        Assert.False(await NotificationIsReadAsync(unknownId));

        Assert.Equal(2, await svc.MarkAllReadAsync(userId));
        Assert.False(await NotificationIsReadAsync(unknownId));
        Assert.True(await NotificationIsReadAsync(directId));
        Assert.True(await NotificationIsReadAsync(budgetId));
    }

    [PostgresFact]
    public async Task ReadTimeAuthorization_CrossTenantNotification_CannotBeAccessedOrModified()
    {
        var tenantId = Guid.CreateVersion7();
        var otherTenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var notificationId = Guid.CreateVersion7();

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await InsertNotificationAsync(conn, otherTenantId, userId, notificationId, "file.available");
        }

        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var svc = new PostgresNotificationService(
            AppConfig(),
            tenantCtx,
            new FakeNotificationRecipientResolver(),
            new UnavailableEmailSender(),
            new InMemoryNotificationBroadcaster());

        Assert.Empty(await svc.InboxAsync(userId, unreadOnly: false, includeArchived: false, null, null, 20));
        Assert.Equal(0, await svc.UnreadCountAsync(userId));

        var markRead = await svc.MarkReadAsync(notificationId, userId, archive: false);
        Assert.True(markRead.IsFailure);
        var archive = await svc.MarkReadAsync(notificationId, userId, archive: true);
        Assert.True(archive.IsFailure);
        Assert.Equal(0, await svc.MarkAllReadAsync(userId));
        Assert.False(await NotificationIsReadAsync(notificationId));
    }

    [PostgresFact]
    public async Task UpdateTemplate_ConcurrentActivations_KeepAtMostOneActiveVersion()
    {
        var tenantId = Guid.CreateVersion7();
        var originalId = Guid.CreateVersion7();
        const string code = "file.available";

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var insert = conn.CreateCommand();
            insert.CommandText = """
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory, created_at)
                VALUES
                    (@id, @tenantId, @code, 'en', 'in_app', 1, 'active', 'Ready {{fileName}}', 'File {{fileName}} is ready', 'file', false, now());
                """;
            insert.Parameters.AddWithValue("id", originalId);
            insert.Parameters.AddWithValue("tenantId", tenantId);
            insert.Parameters.AddWithValue("code", code);
            await insert.ExecuteNonQueryAsync();
        }

        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));
        var tasks = Enumerable.Range(1, 4).Select(i => Task.Run(async () =>
        {
            var svc = new PostgresNotificationService(
                AdminConfig(),
                tenantCtx,
                new FakeNotificationRecipientResolver(),
                new UnavailableEmailSender(),
                new InMemoryNotificationBroadcaster(),
                auditLog: new PostgresAuditLog());
            return await svc.UpdateTemplateAsync(
                originalId,
                new UpdateNotificationTemplateRequest($"V{i} {{{{fileName}}}}", $"Body {i} {{{{fileName}}}}", "active"));
        })).ToArray();

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.True(r.IsSuccess));

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var activeCount = conn.CreateCommand();
            activeCount.CommandText = """
                SELECT COUNT(*) FROM platform.notification_templates
                WHERE tenant_id = @tenantId AND code = @code AND locale = 'en' AND channel = 'in_app' AND status = 'active';
                """;
            activeCount.Parameters.AddWithValue("tenantId", tenantId);
            activeCount.Parameters.AddWithValue("code", code);
            Assert.Equal(1L, Convert.ToInt64(await activeCount.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private async Task<bool> NotificationIsReadAsync(Guid notificationId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var query = conn.CreateCommand();
        query.CommandText = "SELECT read_at FROM platform.notifications WHERE id = @id;";
        query.Parameters.AddWithValue("id", notificationId);
        var value = await query.ExecuteScalarAsync();
        return value is not null and not DBNull;
    }

    private static async Task InsertNotificationAsync(
        NpgsqlConnection conn,
        Guid tenantId,
        Guid recipientId,
        Guid notificationId,
        string templateCode)
    {
        await using var insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO platform.notifications
                (id, tenant_id, intent_id, recipient_id, template_code, category, title, body)
            VALUES
                (@id, @tenantId, @intentId, @recipientId, @templateCode, 'system', 'Title', 'Body');
            """;
        insert.Parameters.AddWithValue("id", notificationId);
        insert.Parameters.AddWithValue("tenantId", tenantId);
        insert.Parameters.AddWithValue("intentId", Guid.CreateVersion7());
        insert.Parameters.AddWithValue("recipientId", recipientId);
        insert.Parameters.AddWithValue("templateCode", templateCode);
        await insert.ExecuteNonQueryAsync();
    }

    private static async Task SeedUserWithRoleAsync(
        NpgsqlConnection conn,
        Guid tenantId,
        Guid userId,
        string roleCode,
        params string[] permCodes)
    {
        await using (var t = conn.CreateCommand())
        {
            t.CommandText = """
                INSERT INTO platform.tenants
                    (id, code, name_ar, name_en, status, plan_code, base_currency, time_zone,
                     default_locale, country_code, permissions_version)
                VALUES (@id, @code, 'مستأجر', 'Tenant', 'active', 'starter', 'EGP', 'Africa/Cairo',
                        'ar', 'EG', 0)
                ON CONFLICT (id) DO NOTHING;
                """;
            t.Parameters.AddWithValue("id", tenantId);
            t.Parameters.AddWithValue("code", $"t-{tenantId:N}");
            await t.ExecuteNonQueryAsync();
        }

        var roleId = Guid.CreateVersion7();
        await using (var u = conn.CreateCommand())
        {
            u.CommandText = """
                INSERT INTO platform.users (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, created_at, updated_at)
                VALUES (@id, @tenantId, @email, 'U', 'U', 'active', 'hash', now(), now());
                """;
            u.Parameters.AddWithValue("id", userId);
            u.Parameters.AddWithValue("tenantId", tenantId);
            u.Parameters.AddWithValue("email", $"{userId:N}@test.local");
            await u.ExecuteNonQueryAsync();
        }

        await using (var r = conn.CreateCommand())
        {
            r.CommandText = """
                INSERT INTO platform.roles (id, tenant_id, code, name_ar, name_en, kind, audience, created_at, updated_at)
                VALUES (@id, @tenantId, @code, @code, @code, 'custom', 'internal', now(), now());
                """;
            r.Parameters.AddWithValue("id", roleId);
            r.Parameters.AddWithValue("tenantId", tenantId);
            r.Parameters.AddWithValue("code", roleCode);
            await r.ExecuteNonQueryAsync();
        }

        await using (var ur = conn.CreateCommand())
        {
            ur.CommandText = """
                INSERT INTO platform.user_roles (id, tenant_id, user_id, role_id, assigned_by)
                VALUES (@id, @tenantId, @userId, @roleId, @userId);
                """;
            ur.Parameters.AddWithValue("id", Guid.CreateVersion7());
            ur.Parameters.AddWithValue("tenantId", tenantId);
            ur.Parameters.AddWithValue("userId", userId);
            ur.Parameters.AddWithValue("roleId", roleId);
            await ur.ExecuteNonQueryAsync();
        }

        foreach (var perm in permCodes)
        {
            await using var rp = conn.CreateCommand();
            rp.CommandText = """
                INSERT INTO platform.role_permissions (tenant_id, role_id, permission_id, created_at)
                SELECT @tenantId, @roleId, p.id, now()
                FROM platform.permissions p
                WHERE p.code = @code
                ON CONFLICT DO NOTHING;
                """;
            rp.Parameters.AddWithValue("tenantId", tenantId);
            rp.Parameters.AddWithValue("roleId", roleId);
            rp.Parameters.AddWithValue("code", perm);
            await rp.ExecuteNonQueryAsync();
        }
    }
}
