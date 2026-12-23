using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Contracts.Tasks;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Tenant.Isolation.Tests.Seed;
using Construction.Platform.Core.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Tenant.Isolation.Tests;

/// <summary>
/// PLT-220 full HTTP tests for Platform tasks: permissions, ETag/If-Match, Idempotency-Key replay,
/// comments, snooze release, Phase 11 end-to-end scenario, and source title/access providers.
/// </summary>
[Collection(TenantIsolationTestGroup.Name)]
public sealed class TasksHttpIntegrationTests(TenantIsolationFixture fixture)
{
    private static Task<TenantSeedContext>? _seed;

    private Task<TenantSeedContext> SeedAsync() => _seed ??= TenantSeedContext.SeedAllAsync(fixture);

    private static HttpRequestMessage Json(HttpMethod method, string url, object? body, Guid? idemKey = null, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (idemKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idemKey.Value.ToString("N"));
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    [TenantIsolationFact]
    public async Task Task_http_flow_enforces_permissions_concurrency_idempotency_comments_and_snooze_release()
    {
        var seed = await SeedAsync();
        var a = seed.TenantA;
        var b = seed.TenantB;
        using var clientA = fixture.CreateAuthenticatedClient(a.TenantId, a.AdminUserId);
        using var clientB = fixture.CreateAuthenticatedClient(b.TenantId, b.AdminUserId);

        var createBody = new
        {
            title = "Phase 11 HTTP task",
            assigneeId = a.AdminUserId,
            projectId = a.ProjectId,
            priority = "high",
            kind = "manual"
        };

        // Idempotency-Key is required.
        using var missingKey = await clientA.SendAsync(Json(HttpMethod.Post, "/api/v1/platform/tasks", createBody));
        Assert.True(
            missingKey.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.PreconditionRequired,
            $"Expected 400/428 without Idempotency-Key, got {(int)missingKey.StatusCode}");

        // Create + replay with the same key returns the same task.
        var key1 = Guid.NewGuid();
        using var create1 = await clientA.SendAsync(Json(HttpMethod.Post, "/api/v1/platform/tasks", createBody, key1));
        Assert.Equal(HttpStatusCode.Created, create1.StatusCode);
        using var createJson = await ReadJsonAsync(create1);
        var taskId = createJson.RootElement.GetProperty("id").GetGuid();
        var rowVersion = createJson.RootElement.GetProperty("rowVersion").GetInt32();
        Assert.True(create1.Headers.ETag is not null, "Create response must include ETag.");

        using var replay = await clientA.SendAsync(Json(HttpMethod.Post, "/api/v1/platform/tasks", createBody, key1));
        Assert.True(replay.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);
        using var replayJson = await ReadJsonAsync(replay);
        Assert.Equal(taskId, replayJson.RootElement.GetProperty("id").GetGuid());

        // If-Match is required and stale versions fail with 412.
        var startUrl = $"/api/v1/platform/tasks/{taskId}/start";
        using var noIfMatch = await clientA.SendAsync(Json(HttpMethod.Post, startUrl, null, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.PreconditionRequired, noIfMatch.StatusCode);

        using var stale = await clientA.SendAsync(Json(HttpMethod.Post, startUrl, null, Guid.NewGuid(), "\"999\""));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        using var start = await clientA.SendAsync(Json(HttpMethod.Post, startUrl, null, Guid.NewGuid(), $"\"{rowVersion}\""));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using var startJson = await ReadJsonAsync(start);
        Assert.Equal("in_progress", startJson.RootElement.GetProperty("status").GetString());
        var nextVersion = startJson.RootElement.GetProperty("rowVersion").GetInt32();

        using var complete = await clientA.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{taskId}/complete",
            new { note = "done via HTTP" },
            Guid.NewGuid(),
            $"\"{nextVersion}\""));
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        using var completeJson = await ReadJsonAsync(complete);
        Assert.Equal("done", completeJson.RootElement.GetProperty("status").GetString());
        var doneVersion = completeJson.RootElement.GetProperty("rowVersion").GetInt32();

        // Final task rejects further transitions.
        using var completeAgain = await clientA.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{taskId}/cancel",
            new { reason = "late cancel" },
            Guid.NewGuid(),
            $"\"{doneVersion}\""));
        Assert.Equal(HttpStatusCode.Conflict, completeAgain.StatusCode);

        // Cross-tenant access is hidden as not found.
        using var crossGet = await clientB.GetAsync($"/api/v1/platform/tasks/{taskId}");
        Assert.True(crossGet.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
        using var crossComments = await clientB.GetAsync($"/api/v1/platform/tasks/{taskId}/comments");
        Assert.True(crossComments.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        // Permissions: an unrelated user without project access cannot read or mutate the task.
        using var clientApprover = fixture.CreateAuthenticatedClient(a.TenantId, a.ApproverUserId);
        using var deniedGet = await clientApprover.GetAsync($"/api/v1/platform/tasks/{taskId}");
        Assert.True(deniedGet.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);

        // Manual task for comments and snooze release.
        using var create2 = await clientA.SendAsync(Json(HttpMethod.Post, "/api/v1/platform/tasks", createBody, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, create2.StatusCode);
        using var create2Json = await ReadJsonAsync(create2);
        var task2Id = create2Json.RootElement.GetProperty("id").GetGuid();

        // Comments: create, list, edit, delete.
        using var comment = await clientA.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{task2Id}/comments",
            new { body = "first comment", visibility = "internal" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, comment.StatusCode);
        using var commentJson = await ReadJsonAsync(comment);
        var commentId = commentJson.RootElement.GetProperty("id").GetGuid();

        using var listComments = await clientA.GetAsync($"/api/v1/platform/tasks/{task2Id}/comments");
        Assert.Equal(HttpStatusCode.OK, listComments.StatusCode);
        using var listCommentsJson = await ReadJsonAsync(listComments);
        Assert.Contains(listCommentsJson.RootElement.GetProperty("items").EnumerateArray(), c => c.GetProperty("id").GetGuid() == commentId);

        using var editComment = await clientA.SendAsync(Json(
            HttpMethod.Patch,
            $"/api/v1/platform/tasks/{task2Id}/comments/{commentId}",
            new { body = "edited comment" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, editComment.StatusCode);
        using var editJson = await ReadJsonAsync(editComment);
        Assert.Equal("edited comment", editJson.RootElement.GetProperty("body").GetString());

        using var deleteComment = await clientA.SendAsync(Json(
            HttpMethod.Delete,
            $"/api/v1/platform/tasks/{task2Id}/comments/{commentId}",
            null,
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NoContent, deleteComment.StatusCode);

        // Snooze then release via the background job once the time has passed.
        using var create2Read = await clientA.GetAsync($"/api/v1/platform/tasks/{task2Id}");
        using var task2Json = await ReadJsonAsync(create2Read);
        var task2Version = task2Json.RootElement.GetProperty("rowVersion").GetInt32();
        var snoozeUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        using var snooze = await clientA.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{task2Id}/snooze",
            new { snoozedUntil = snoozeUntil, reason = "waiting" },
            Guid.NewGuid(),
            $"\"{task2Version}\""));
        Assert.Equal(HttpStatusCode.OK, snooze.StatusCode);
        using var snoozeJson = await ReadJsonAsync(snooze);
        Assert.Equal("snoozed", snoozeJson.RootElement.GetProperty("status").GetString());

        await using (var connection = await fixture.OpenAdminConnectionAsync())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE platform.tasks SET snoozed_until = now() - interval '1 minute' WHERE id = @id";
            command.Parameters.AddWithValue("id", task2Id);
            await command.ExecuteNonQueryAsync();
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var job = scope.ServiceProvider.GetServices<IJob>()
                .First(j => string.Equals(j.JobName, "platform_task_snooze_release", StringComparison.Ordinal));
            var clock = scope.ServiceProvider.GetRequiredService<Construction.Kernel.IClock>();
            await job.RunAsync(
                new JobContext(new Construction.Kernel.Tenancy.TenantId(a.TenantId), Guid.NewGuid(), clock),
                CancellationToken.None);
        }

        using var afterRelease = await clientA.GetAsync($"/api/v1/platform/tasks/{task2Id}");
        Assert.Equal(HttpStatusCode.OK, afterRelease.StatusCode);
        using var afterReleaseJson = await ReadJsonAsync(afterRelease);
        Assert.Equal("open", afterReleaseJson.RootElement.GetProperty("status").GetString());
    }

    [TenantIsolationFact]
    public async Task External_users_see_only_shared_comments_and_moderation_overrides_edit_window()
    {
        var seed = await SeedAsync();
        var a = seed.TenantA;
        using var clientAdmin = fixture.CreateAuthenticatedClient(a.TenantId, a.AdminUserId);
        var externalUserId = await SeedExternalUserAsync(a);

        await using (var conn = await fixture.OpenAdminConnectionAsync())
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "UPDATE platform.tasks SET assignee_id = @uid WHERE id = @id";
            cmd.Parameters.AddWithValue("uid", externalUserId);
            cmd.Parameters.AddWithValue("id", a.TaskId);
            await cmd.ExecuteNonQueryAsync();
        }

        using var clientExternal = fixture.CreateAuthenticatedClient(
            a.TenantId, externalUserId, "external@isolation.test");

        using var internalComment = await clientAdmin.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{a.TaskId}/comments",
            new { body = "Internal note", visibility = "internal" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, internalComment.StatusCode);
        using var internalJson = await ReadJsonAsync(internalComment);
        var internalId = internalJson.RootElement.GetProperty("id").GetGuid();

        using var sharedComment = await clientExternal.SendAsync(Json(
            HttpMethod.Post,
            $"/api/v1/platform/tasks/{a.TaskId}/comments",
            new { body = "Shared note", visibility = "shared_external" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, sharedComment.StatusCode);
        using var sharedJson = await ReadJsonAsync(sharedComment);
        var sharedId = sharedJson.RootElement.GetProperty("id").GetGuid();

        using var externalList = await clientExternal.GetAsync($"/api/v1/platform/tasks/{a.TaskId}/comments");
        Assert.Equal(HttpStatusCode.OK, externalList.StatusCode);
        using var externalListJson = await ReadJsonAsync(externalList);
        var externalIds = externalListJson.RootElement.GetProperty("items").EnumerateArray()
            .Select(c => c.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Contains(sharedId, externalIds);
        Assert.DoesNotContain(internalId, externalIds);

        using var adminList = await clientAdmin.GetAsync($"/api/v1/platform/tasks/{a.TaskId}/comments");
        Assert.Equal(HttpStatusCode.OK, adminList.StatusCode);
        using var adminListJson = await ReadJsonAsync(adminList);
        var adminIds = adminListJson.RootElement.GetProperty("items").EnumerateArray()
            .Select(c => c.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Contains(sharedId, adminIds);
        Assert.Contains(internalId, adminIds);

        // Close the author edit window, then check that the author is blocked and a moderator is not.
        await using (var conn = await fixture.OpenAdminConnectionAsync())
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "UPDATE platform.task_comments SET created_at = now() - interval '1 hour' WHERE id = @id";
            cmd.Parameters.AddWithValue("id", sharedId);
            await cmd.ExecuteNonQueryAsync();
        }

        using var authorEdit = await clientExternal.SendAsync(Json(
            HttpMethod.Patch,
            $"/api/v1/platform/tasks/{a.TaskId}/comments/{sharedId}",
            new { body = "Late external edit" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Conflict, authorEdit.StatusCode);

        using var moderatorEdit = await clientAdmin.SendAsync(Json(
            HttpMethod.Patch,
            $"/api/v1/platform/tasks/{a.TaskId}/comments/{sharedId}",
            new { body = "Moderated by admin" },
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, moderatorEdit.StatusCode);
        using var moderatorJson = await ReadJsonAsync(moderatorEdit);
        Assert.Equal("Moderated by admin", moderatorJson.RootElement.GetProperty("body").GetString());

        using var externalDelete = await clientExternal.SendAsync(Json(
            HttpMethod.Delete,
            $"/api/v1/platform/tasks/{a.TaskId}/comments/{internalId}",
            null,
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, externalDelete.StatusCode);

        using var moderatorDelete = await clientAdmin.SendAsync(Json(
            HttpMethod.Delete,
            $"/api/v1/platform/tasks/{a.TaskId}/comments/{internalId}",
            null,
            Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NoContent, moderatorDelete.StatusCode);
    }

    private async Task<Guid> SeedExternalUserAsync(TenantSeedData tenantSeed)
    {
        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        await fixture.InTenantScopeAsync(tenantSeed.TenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            var tenant = new TenantId(tenantSeed.TenantId);
            var now = DateTimeOffset.UtcNow;
            db.Roles.Add(Role.CreateSystem(
                roleId, tenant, "external_commenter", "معلق خارجي", "External Commenter",
                "Limited external commenter", Role.AudienceExternal, true, now));
            var external = User.Create(
                userId, tenant, $"external-{userId:N}@isolation.test", "مستخدم خارجي", "External User");
            external.SetPassword("hashed_pw_placeholder", DateTimeOffset.UtcNow);
            db.Users.Add(external);
            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenant, userId, roleId, null, null, now, null));
            var permissionId = await db.Permissions
                .Where(p => p.Code == "platform.comment.create")
                .Select(p => p.Id)
                .FirstAsync();
            db.RolePermissions.Add(RolePermission.Create(
                Guid.NewGuid(), tenant, roleId, permissionId, FieldScope.All, now));
            await db.SaveChangesAsync();
        });
        return userId;
    }

    [TenantIsolationFact]
    public async Task Closeout_raise_and_close_publish_events_that_create_and_resolve_snag_task()
    {
        var seed = await SeedAsync();
        var a = seed.TenantA;
        using var clientA = fixture.CreateAuthenticatedClient(a.TenantId, a.AdminUserId);

        using var raise = await clientA.SendAsync(Json(HttpMethod.Post, "/api/v1/closeout/punch-items", new
        {
            projectId = a.ProjectId,
            title = "Leaking pipe in level 2",
            description = "Water leak under sink",
            severity = "high",
            isCritical = true,
            phase = "pre_handover"
        }));
        Assert.Equal(HttpStatusCode.Created, raise.StatusCode);
        using var raisedJson = await ReadJsonAsync(raise);
        var punchId = raisedJson.RootElement.GetProperty("id").GetGuid();
        var punchNo = raisedJson.RootElement.GetProperty("punchNo").GetString();
        Assert.False(string.IsNullOrWhiteSpace(punchNo));

        var raisedMsg = await ReadOutboxAsync(a.TenantId, "closeout.punch_item.raised.v1");
        Assert.NotNull(raisedMsg);
        await fixture.Factory.Services.GetRequiredService<IOutboxConsumerRegistry>().DeliverAsync(raisedMsg!);

        var raisedStatus = await ReadTaskStatusAsync(a.ProjectId, punchId);
        Assert.Equal("open", raisedStatus);

        using var close = await clientA.SendAsync(Json(
            HttpMethod.Post, $"/api/v1/closeout/punch-items/{punchId}/close", new { closureKind = "verified" }));
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        using var closedJson = await ReadJsonAsync(close);
        Assert.Equal("closed", closedJson.RootElement.GetProperty("status").GetString());

        var closedMsg = await ReadOutboxAsync(a.TenantId, "closeout.punch_item.closed.v1");
        Assert.NotNull(closedMsg);
        await fixture.Factory.Services.GetRequiredService<IOutboxConsumerRegistry>().DeliverAsync(closedMsg!);

        var closedStatus = await ReadTaskStatusAsync(a.ProjectId, punchId);
        Assert.Equal("done", closedStatus);
    }

    private async Task<OutboxMessage?> ReadOutboxAsync(Guid tenantId, string type)
    {
        await using var conn = await fixture.OpenAdminConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                   occurred_at, attempts, next_attempt_at, locked_by, locked_until, dispatched_at, dead_at,
                   correlation_id, causation_id, actor_id, project_id
            FROM platform.outbox
            WHERE tenant_id = @tid AND type = @type
            ORDER BY occurred_at DESC LIMIT 1
            """;
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("type", type);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new OutboxMessage
        {
            Id = reader.GetGuid(0),
            TenantId = reader.GetGuid(1),
            AggregateType = reader.GetString(2),
            AggregateId = reader.GetGuid(3),
            AggregateVersion = reader.GetInt64(4),
            Type = reader.GetString(5),
            Payload = reader.GetString(6),
            OccurredAt = reader.GetFieldValue<DateTimeOffset>(7),
            Attempts = reader.GetInt32(8),
            NextAttemptAt = reader.GetFieldValue<DateTimeOffset>(9),
            LockedBy = reader.IsDBNull(10) ? null : reader.GetString(10),
            LockedUntil = reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11),
            DispatchedAt = reader.IsDBNull(12) ? null : reader.GetFieldValue<DateTimeOffset>(12),
            DeadAt = reader.IsDBNull(13) ? null : reader.GetFieldValue<DateTimeOffset>(13),
            CorrelationId = reader.GetGuid(14),
            CausationId = reader.IsDBNull(15) ? null : reader.GetGuid(15),
            ActorId = reader.IsDBNull(16) ? null : reader.GetGuid(16),
            ProjectId = reader.IsDBNull(17) ? null : reader.GetGuid(17)
        };
    }

    private async Task<string?> ReadTaskStatusAsync(Guid projectId, Guid punchId)
    {
        await using var conn = await fixture.OpenAdminConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT status FROM platform.tasks
            WHERE project_id = @pid AND source_key = @key
            ORDER BY created_at DESC LIMIT 1
            """;
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("key", $"closeout.punch_item.raised:{punchId}");
        var value = await cmd.ExecuteScalarAsync();
        return value as string;
    }

    [TenantIsolationFact]
    public async Task Task_source_title_and_access_providers_apply_to_seeded_records()
    {
        var seed = await SeedAsync();
        var a = seed.TenantA;
        var refs = new TaskSourceRef[]
        {
            new("procurement.purchase_order", a.PurchaseOrderId),
            new("contracts.guarantee", a.GuaranteeId),
            new("planning.site_request", a.SiteRequestId),
            new("docs.document", a.DocumentId),
            new("cost.budget", a.BudgetId)
        };

        await fixture.InTenantScopeAsync(a.TenantId, async sp =>
        {
            var titles = await sp.GetRequiredService<ITaskSourceTitleLookup>().GetAsync(a.TenantId, refs);
            var po = titles.Single(kv => kv.Key == refs[0]).Value;
            Assert.False(string.IsNullOrWhiteSpace(po.Code));
            Assert.False(string.IsNullOrWhiteSpace(po.Title));
            var guarantee = titles.Single(kv => kv.Key == refs[1]).Value;
            Assert.False(string.IsNullOrWhiteSpace(guarantee.Code));
            Assert.False(string.IsNullOrWhiteSpace(guarantee.Title));
            Assert.Equal(refs.Length, titles.Count);

            var access = sp.GetRequiredService<ITaskSourceAccessLookup>();
            var adminDenied = await access.GetInaccessibleAsync(a.TenantId, a.AdminUserId, refs);
            Assert.DoesNotContain(refs[0], adminDenied);
            Assert.DoesNotContain(refs[1], adminDenied);
            Assert.DoesNotContain(refs[2], adminDenied);

            // Approver has tenant-wide project visibility, so project records stay visible,
            // but a site request raised by another user is hidden by the requester-only rule.
            var approverDenied = await access.GetInaccessibleAsync(a.TenantId, a.ApproverUserId, refs);
            Assert.Contains(refs[2], approverDenied);
            Assert.DoesNotContain(refs[0], approverDenied);
            Assert.DoesNotContain(refs[1], approverDenied);

            // Missing record is denied even for an admin.
            var missing = new TaskSourceRef[] { new("procurement.purchase_order", Guid.NewGuid()) };
            var missingDenied = await access.GetInaccessibleAsync(a.TenantId, a.AdminUserId, missing);
            Assert.Contains(missing[0], missingDenied);
        });
    }
}
