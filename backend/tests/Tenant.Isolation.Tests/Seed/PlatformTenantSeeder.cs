using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

public sealed record PlatformSeedResult(
    Guid TenantId,
    string TenantCode,
    string Marker,
    Guid AdminUserId,
    Guid ApproverUserId,
    Guid CustomRoleId,
    Guid ApprovalPolicyId,
    Guid ApprovalInstanceId,
    Guid FileId,
    Guid ImportBatchId,
    Guid NotificationId,
    Guid NotificationTemplateId,
    string NumberSeriesCode,
    Guid DeadOutboxId,
    Guid AuditLogId,
    Guid TaskId,
    Guid TaskCommentId,
    Guid SavedViewId);

public static class PlatformTenantSeeder
{
    public static async Task<PlatformSeedResult> SeedBaseAsync(
        TenantIsolationFixture fixture,
        string tenantCode,
        string marker,
        CancellationToken ct = default)
    {
        var (tenantId, users) = await fixture.ProvisionTenantAsync(
            tenantCode,
            ["tenant_admin", "owner_executive"],
            ct);

        var adminUserId = users["tenant_admin"];
        var approverUserId = users["owner_executive"];
        var tenant = TenantId.From(tenantId);
        var now = DateTimeOffset.UtcNow;

        var customRoleId = Guid.NewGuid();
        var approvalPolicyId = Guid.NewGuid();
        var approvalInstanceId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var importBatchId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        var notificationTemplateId = Guid.NewGuid();
        var numberSeriesCode = $"ISOL_{marker[..6].ToUpperInvariant()}";
        var deadOutboxId = Guid.NewGuid();
        var auditLogId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var taskCommentId = Guid.NewGuid();
        var savedViewId = Guid.NewGuid();

        // Assign real system business roles to the test actor via platform.user_roles instead of
        // mutating the system tenant_admin role (preserving Spec 01 §2 / BR-PLT-14 compliance).
        string[] businessRoleCodes =
        [
            "owner_executive",
            "project_manager",
            "procurement_officer",
            "finance_controller",
            "document_controller",
            "superintendent",
            "cost_qs_engineer",
            "contracts_manager"
        ];

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            var existingRoleIds = await db.UserRoles
                .Where(ur => ur.TenantId == tenant && ur.UserId == adminUserId)
                .Select(ur => ur.RoleId)
                .ToHashSetAsync(ct);

            var businessRoles = await db.Roles
                .AsNoTracking()
                .Where(r => r.TenantId == tenant && businessRoleCodes.Contains(r.Code))
                .ToListAsync(ct);

            if (businessRoles.Count != businessRoleCodes.Length)
            {
                var found = businessRoles.Select(r => r.Code).ToHashSet(StringComparer.Ordinal);
                var missing = businessRoleCodes.Where(c => !found.Contains(c));
                throw new InvalidOperationException(
                    $"Expected all system business roles to exist for tenant '{tenantId}', missing: {string.Join(", ", missing)}.");
            }

            foreach (var role in businessRoles)
            {
                if (!existingRoleIds.Contains(role.Id))
                {
                    db.UserRoles.Add(UserRole.Create(
                        Guid.NewGuid(), tenant, adminUserId, role.Id, validFrom: null, validTo: null, assignedAt: now, assignedBy: adminUserId));
                }
            }

            if (sp.GetService<Construction.Platform.Core.Application.Outbox.IDeadLetterStore>()
                is Construction.Platform.Infrastructure.Application.InMemoryDeadLetterStore inMemoryDeadLetterStore)
            {
                deadOutboxId = inMemoryDeadLetterStore
                    .Seed(tenantId, type: "platform.test.dead.v1", lastError: marker)
                    .Id;
            }

            var customRole = Role.CreateCustom(
                customRoleId,
                tenant,
                $"custom.iso_{marker[..6].ToLowerInvariant()}",
                $"دور {marker}",
                $"Role {marker}",
                $"Isolation role {marker}",
                now);
            db.Roles.Add(customRole);
            var roleViewPermId = await db.Permissions.AsNoTracking()
                .Where(p => p.Code == "platform.role.view")
                .Select(p => p.Id)
                .SingleAsync(ct);
            db.RolePermissions.Add(RolePermission.Create(
                Guid.NewGuid(), tenant, customRoleId, roleViewPermId, FieldScope.All, now));
            db.RoleLimits.Add(RoleLimit.Create(
                Guid.NewGuid(), tenant, customRoleId, "procurement.purchase_order", 10000m, false, "EGP"));

            await db.SaveChangesAsync(ct);
        });

        await using (var adminConn = await fixture.OpenAdminConnectionAsync(ct))
        {
            var seriesId = Guid.NewGuid();
            var stepPolicyId = Guid.NewGuid();
            var stepInstanceId = Guid.NewGuid();
            var importRowId = Guid.NewGuid();
            var importErrId = Guid.NewGuid();
            var fileLinkId = Guid.NewGuid();
            var outboxId = Guid.NewGuid();
            var allocId = Guid.NewGuid();
            var prefId = Guid.NewGuid();
            var approvalDecisionId = Guid.NewGuid();

            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO platform.approval_policies
                    (id, tenant_id, code, record_type, min_amount, currency, priority, is_active, effective_from, version, created_at)
                VALUES
                    (@polId, @tid, @polCode, 'procurement.purchase_order', 0, 'EGP', 10, true, CURRENT_DATE, 1, now());

                INSERT INTO platform.approval_policy_steps
                    (id, tenant_id, policy_id, step_order, approver_source, approver_ids)
                VALUES
                    (@polStepId, @tid, @polId, 1, 'user', ARRAY[@approver]::uuid[]);

                INSERT INTO platform.approval_instances
                    (id, tenant_id, record_type, record_id, requester_id, requested_at, status, policy_code, policy_version, amount, currency, row_version)
                VALUES
                    (@instId, @tid, 'procurement.purchase_order', @instId, @admin, now(), 'pending', @polCode, 1, 5000, 'EGP', 1);

                INSERT INTO platform.approval_steps
                    (id, tenant_id, instance_id, step_order, status, approver_ids)
                VALUES
                    (@instStepId, @tid, @instId, 1, 'pending', ARRAY[@approver]::uuid[]);

                INSERT INTO platform.approval_decisions
                    (id, tenant_id, instance_id, step_id, actor_id, action, comment, decided_at)
                VALUES
                    (@decisionId, @tid, @instId, @instStepId, @approver, 'approve', NULL, now());

                INSERT INTO platform.files
                    (id, tenant_id, storage_key, original_name, content_type, declared_content_type, size_bytes, status, scan_status, uploaded_by, visibility, legal_hold, row_version, created_at)
                VALUES
                    (@fileId, @tid, @storageKey, @fileName, 'application/pdf', 'application/pdf', 128, 'available', 'clean', @admin, 'internal', false, 1, now());

                INSERT INTO platform.file_links
                    (id, tenant_id, file_id, entity_type, entity_id, sort_order, created_at)
                VALUES
                    (@fileLinkId, @tid, @fileId, 'platform.tenant', @tid, 0, now());

                INSERT INTO platform.import_batches
                    (id, tenant_id, number, import_type, mode, status, verification_status, source_file_id, rows_total, rows_ok, rows_error, rows_warning, rows_committed, created_by, created_at, updated_at)
                VALUES
                    (@impId, @tid, @impNumber, 'core.cost_codes', 'all_or_nothing', 'preview_ready', 'unverified', @fileId, 1, 0, 1, 0, 0, @admin, now(), now());

                INSERT INTO platform.import_rows
                    (id, tenant_id, batch_id, row_no, raw, status)
                VALUES
                    (@impRowId, @tid, @impId, 1, '{"code":"CC-1"}'::jsonb, 'error');

                INSERT INTO platform.import_row_errors
                    (id, tenant_id, batch_id, row_no, column_key, severity, code, message_ar, message_en)
                VALUES
                    (@impErrId, @tid, @impId, 1, 'code', 'error', 'validation.required', @errMsg, @errMsg);

                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory, created_at)
                VALUES
                    (@ntId, @tid, @ntCode, 'en', 'in_app', 1, 'active', @marker, @marker, 'system', false, now());

                INSERT INTO platform.notifications
                    (id, tenant_id, intent_id, recipient_id, template_code, category, title, body, priority, params, created_at)
                VALUES
                    (@notId, @tid, @notId, @admin, @ntCode, 'system', @marker, @marker, 'normal', '{}'::jsonb, now());

                INSERT INTO platform.notification_preferences
                    (id, tenant_id, user_id, category, channel, enabled, digest_mode, updated_at)
                VALUES
                    (@prefId, @tid, @admin, 'system', 'in_app', true, 'immediate', now());

                INSERT INTO platform.number_series
                    (id, tenant_id, code, prefix, padding, scope, format, start_value, step, is_locked, row_version, created_at)
                VALUES
                    (@nsId, @tid, @nsCode, 'ISO-', 4, 'tenant', '{prefix}{seq}', 1, 1, false, 1, now());

                INSERT INTO platform.number_allocations
                    (id, tenant_id, series_id, scope_key, seq_value, number, allocated_at)
                VALUES
                    (@allocId, @tid, @nsId, 'tenant', 1, @allocNum, now());

                INSERT INTO platform.outbox
                    (id, tenant_id, type, payload, aggregate_type, aggregate_id, aggregate_version, occurred_at)
                VALUES
                    (@outboxId, @tid, 'platform.test.v1', '{}'::jsonb, 'tenant', @tid, 1, now());

                INSERT INTO platform.outbox_dead
                    (id, original_event_id, tenant_id, type, payload, aggregate_type, aggregate_id, aggregate_version, attempts, dead_at, resolution)
                VALUES
                    (@deadId, @deadId, @tid, 'platform.test.dead.v1', '{}'::jsonb, 'tenant', @tid, 1, 5, now(), 'open');

                INSERT INTO platform.audit_log
                    (id, tenant_id, at, user_id, entity_type, entity_id, action, reason, chain_seq, prev_hash, row_hash)
                SELECT
                    @audId,
                    @tid,
                    now(),
                    @admin,
                    'role',
                    @customRoleId,
                    'isolation.seed',
                    @marker,
                    COALESCE((SELECT MAX(chain_seq) FROM platform.audit_log WHERE tenant_id = @tid), 0) + 1,
                    (SELECT row_hash FROM platform.audit_log WHERE tenant_id = @tid ORDER BY chain_seq DESC LIMIT 1),
                    decode(repeat('ab', 32), 'hex');

                INSERT INTO platform.tasks
                    (id, tenant_id, number, kind, title_text, description, status, priority, assignee_id, assigned_by, row_version, created_at, created_by)
                VALUES
                    (@taskId, @tid, @taskNumber, 'manual', @marker, @marker, 'open', 'normal', @admin, @admin, 1, now(), @admin);

                INSERT INTO platform.task_comments
                    (id, tenant_id, entity_type, entity_id, author_id, body, visibility, row_version, created_at)
                VALUES
                    (@taskCommentId, @tid, 'platform.task', @taskId, @admin, @marker, 'internal', 1, now());

                INSERT INTO platform.saved_views
                    (id, tenant_id, user_id, module, view_key, name, state_json, is_shared, is_default, row_version, created_at, updated_at)
                VALUES
                    (@savedViewId, @tid, @admin, 'platform', 'tasks.board', @marker, '{"filter":"open"}'::jsonb, false, true, 1, now(), now());
                """,
                adminConn);

            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("admin", adminUserId);
            cmd.Parameters.AddWithValue("approver", approverUserId);
            cmd.Parameters.AddWithValue("polId", approvalPolicyId);
            cmd.Parameters.AddWithValue("polCode", $"pol-{marker}");
            cmd.Parameters.AddWithValue("polStepId", stepPolicyId);
            cmd.Parameters.AddWithValue("instId", approvalInstanceId);
            cmd.Parameters.AddWithValue("instStepId", stepInstanceId);
            cmd.Parameters.AddWithValue("decisionId", approvalDecisionId);
            cmd.Parameters.AddWithValue("fileId", fileId);
            cmd.Parameters.AddWithValue("storageKey", $"t/{tenantId}/2026/01/{fileId}.pdf");
            cmd.Parameters.AddWithValue("fileName", $"{marker}.pdf");
            cmd.Parameters.AddWithValue("fileLinkId", fileLinkId);
            cmd.Parameters.AddWithValue("impId", importBatchId);
            cmd.Parameters.AddWithValue("impNumber", $"IMP-{marker}");
            cmd.Parameters.AddWithValue("impRowId", importRowId);
            cmd.Parameters.AddWithValue("impErrId", importErrId);
            cmd.Parameters.AddWithValue("errMsg", $"Error {marker}");
            cmd.Parameters.AddWithValue("ntId", notificationTemplateId);
            cmd.Parameters.AddWithValue("ntCode", $"tmpl.{marker}");
            cmd.Parameters.AddWithValue("notId", notificationId);
            cmd.Parameters.AddWithValue("prefId", prefId);
            cmd.Parameters.AddWithValue("nsId", seriesId);
            cmd.Parameters.AddWithValue("nsCode", numberSeriesCode);
            cmd.Parameters.AddWithValue("allocId", allocId);
            cmd.Parameters.AddWithValue("allocNum", $"ISO-{marker}-0001");
            cmd.Parameters.AddWithValue("outboxId", outboxId);
            cmd.Parameters.AddWithValue("deadId", deadOutboxId);
            cmd.Parameters.AddWithValue("audId", auditLogId);
            cmd.Parameters.AddWithValue("customRoleId", customRoleId);
            cmd.Parameters.AddWithValue("marker", marker);
            cmd.Parameters.AddWithValue("taskId", taskId);
            cmd.Parameters.AddWithValue("taskCommentId", taskCommentId);
            cmd.Parameters.AddWithValue("savedViewId", savedViewId);
            cmd.Parameters.AddWithValue("taskNumber", $"TSK-{marker}");
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return new PlatformSeedResult(
            tenantId,
            tenantCode,
            marker,
            adminUserId,
            approverUserId,
            customRoleId,
            approvalPolicyId,
            approvalInstanceId,
            fileId,
            importBatchId,
            notificationId,
            notificationTemplateId,
            numberSeriesCode,
            deadOutboxId,
            auditLogId,
            taskId,
            taskCommentId,
            savedViewId);
    }

    public static async Task<(Guid ProjectMemberId, Guid ProjectMemberAuditLogId)> SeedProjectMemberAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid projectId,
        Guid userId,
        Guid assignedBy,
        CancellationToken ct = default)
    {
        Guid projectMemberId = Guid.Empty;
        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            var tenant = TenantId.From(tenantId);
            var existingId = await db.ProjectMembers
                .Where(pm => pm.TenantId == tenant && pm.ProjectId == projectId && pm.UserId == userId)
                .Select(pm => pm.Id)
                .FirstOrDefaultAsync(ct);

            if (existingId != Guid.Empty)
            {
                projectMemberId = existingId;
            }
            else
            {
                projectMemberId = Guid.NewGuid();
                db.ProjectMembers.Add(ProjectMember.Create(
                    projectMemberId,
                    tenant,
                    projectId,
                    userId,
                    ["tenant_admin", "owner_executive", "project_manager", "procurement_officer", "finance_controller", "document_controller", "superintendent", "cost_qs_engineer", "contracts_manager"],
                    null,
                    true,
                    assignedBy,
                    DateTimeOffset.UtcNow));
                await db.SaveChangesAsync(ct);
            }
        });

        var projectMemberAuditLogId = Guid.NewGuid();
        await using var adminConn = await fixture.OpenAdminConnectionAsync(ct);
        await using (var updateCmd = new NpgsqlCommand(
            """
            UPDATE platform.project_members
            SET role_codes = ARRAY['tenant_admin', 'owner_executive', 'project_manager', 'procurement_officer', 'finance_controller', 'document_controller', 'superintendent', 'cost_qs_engineer', 'contracts_manager']::text[],
                can_see_costs = true
            WHERE tenant_id = @tid AND id = @memberId;
            """,
            adminConn))
        {
            updateCmd.Parameters.AddWithValue("tid", tenantId);
            updateCmd.Parameters.AddWithValue("memberId", projectMemberId);
            var updated = await updateCmd.ExecuteNonQueryAsync(ct);
            if (updated != 1)
            {
                throw new InvalidOperationException(
                    $"Expected 1 platform.project_members row updated for tenant '{tenantId}' member '{projectMemberId}', got {updated}.");
            }
        }

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO platform.audit_log
                (id, tenant_id, at, user_id, entity_type, entity_id, action, reason, chain_seq, prev_hash, row_hash)
            SELECT
                @audId,
                @tid,
                now(),
                @uid,
                'project_member',
                @memberId,
                'isolation.project_member_seed',
                'project_member_seed',
                COALESCE((SELECT MAX(chain_seq) FROM platform.audit_log WHERE tenant_id = @tid), 0) + 1,
                (SELECT row_hash FROM platform.audit_log WHERE tenant_id = @tid ORDER BY chain_seq DESC LIMIT 1),
                decode(repeat('cd', 32), 'hex');
            """,
            adminConn);
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("memberId", projectMemberId);
        cmd.Parameters.AddWithValue("uid", userId);
        cmd.Parameters.AddWithValue("audId", projectMemberAuditLogId);
        await cmd.ExecuteNonQueryAsync(ct);

        return (projectMemberId, projectMemberAuditLogId);
    }
}
