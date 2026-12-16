using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

public sealed record PlanningDocsReportingSeedResult(
    Guid DocumentId,
    Guid ScheduleId,
    Guid BaselineId,
    Guid DailyReportId,
    Guid ProgressEntryId,
    Guid SiteRequestId,
    Guid ExceptionId);

public static class PlanningDocsReportingSeeder
{
    public static async Task<PlanningDocsReportingSeedResult> SeedAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid actorId,
        Guid projectId,
        Guid workPackageId,
        Guid zoneId,
        Guid fileId,
        string marker,
        CancellationToken ct = default)
    {
        var documentId = Guid.NewGuid();
        var scheduleId = Guid.NewGuid();
        var activityId = Guid.NewGuid();
        var baselineId = Guid.NewGuid();
        var dailyReportId = Guid.NewGuid();
        var progressEntryId = Guid.NewGuid();
        var siteRequestId = Guid.NewGuid();
        var exceptionId = Guid.NewGuid();

        await using var adminConn = await fixture.OpenAdminConnectionAsync(ct);
        var revId = Guid.NewGuid();

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO docs.documents
                (id, tenant_id, project_id, document_type_code, title_ar, title_en, external_ref, current_revision_id, status, created_at, updated_at)
            VALUES
                (@docId, @tid, @pid, 'RFI', @titleAr, @titleEn, @extRef, @revId, 'uploaded', now(), now());

            INSERT INTO docs.document_revisions
                (id, tenant_id, document_id, revision_no, revision_label, file_id, issue_date, received_date, status, is_current, created_at, updated_at)
            VALUES
                (@revId, @tid, @docId, 1, 'Rev A', @fileId, DATE '2026-01-10', DATE '2026-01-10', 'uploaded', true, now(), now());

            INSERT INTO planning.schedules
                (id, tenant_id, project_id, name, start_date, data_date, is_dirty, status, revision, created_at, updated_at)
            VALUES
                (@schId, @tid, @pid, @schName, DATE '2026-01-01', DATE '2026-01-15', false, 'active', 1, now(), now());

            INSERT INTO planning.activities
                (id, tenant_id, schedule_id, project_id, work_package_id, zone_id, wbs_code, activity_code, name_ar, name_en, type, duration_days, is_critical, is_pinned, is_deleted, created_at, updated_at)
            VALUES
                (@actId, @tid, @schId, @pid, @wpId, @zoneId, '1.1', @actCode, @titleAr, @titleEn, 'task', 10, false, false, false, now(), now());

            INSERT INTO planning.baselines
                (id, tenant_id, schedule_id, project_id, baseline_no, name, version, is_current, status, created_at, updated_at)
            VALUES
                (@blId, @tid, @schId, @pid, @blNo, @blName, 1, true, 'approved', now(), now());

            INSERT INTO planning.daily_reports
                (id, tenant_id, project_id, report_no, report_date, author_id, manpower_total, work_stopped, is_late, status, created_at, updated_at)
            VALUES
                (@drId, @tid, @pid, @drNo, DATE '2026-01-15', @actor, 5, false, false, 'draft', now(), now());

            INSERT INTO planning.progress_entries
                (id, tenant_id, entry_no, project_id, work_package_id, activity_id, zone_id, entry_date, method, quantity_done, unit_code, reported_pct, status, entered_by, version, stage_lines_json, created_at, updated_at)
            VALUES
                (@peId, @tid, @peNo, @pid, @wpId, @actId, @zoneId, DATE '2026-01-15', 'quantity', 25, 'm', 25, 'entered', @actor, 1, '[]'::jsonb, now(), now());

            INSERT INTO planning.site_requests
                (id, tenant_id, project_id, work_package_id, activity_id, zone_id, client_request_id, request_no, requested_by, needed_by_date, request_type, currency, priority, status, changes_json, created_at, updated_at)
            VALUES
                (@srId, @tid, @pid, @wpId, @actId, @zoneId, @srId, @srNo, @actor, DATE '2026-02-01', 'material', 'EGP', 'normal', 'submitted', '[]'::jsonb, now(), now());

            INSERT INTO reporting.rm_project
                (tenant_id, project_id, code, name_ar, status, currency, actual_pct, as_of)
            VALUES
                (@tid, @pid, @pcode, @titleAr, 'active', 'EGP', 0.25, now())
            ON CONFLICT (tenant_id, project_id) DO NOTHING;

            INSERT INTO reporting.rm_trade_scorecard
                (tenant_id, project_id, work_package_id, is_archived, as_of)
            VALUES
                (@tid, @pid, @wpId, false, now())
            ON CONFLICT DO NOTHING;

            INSERT INTO reporting.exception_rules
                (tenant_id, rule_code, is_enabled, severity, threshold_1, updated_at)
            VALUES
                (@tid, @ruleCode, true, 'warning', 10.0, now())
            ON CONFLICT DO NOTHING;

            INSERT INTO reporting.rm_exceptions
                (id, tenant_id, exception_key, rule_code, category, severity, state, project_id, ref_type, ref_id, first_seen_at, last_seen_at, row_version)
            VALUES
                (@excId, @tid, @excKey, @ruleCode, 'cost', 'warning', 'open', @pid, 'project', @pid, now(), now(), 1);
            """,
            adminConn);

        cmd.Parameters.AddWithValue("docId", documentId);
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("wpId", workPackageId);
        cmd.Parameters.AddWithValue("zoneId", zoneId);
        cmd.Parameters.AddWithValue("actor", actorId);
        cmd.Parameters.AddWithValue("titleAr", $"مستند {marker}");
        cmd.Parameters.AddWithValue("titleEn", $"Doc {marker}");
        cmd.Parameters.AddWithValue("extRef", $"REF-{marker}");
        cmd.Parameters.AddWithValue("revId", revId);
        cmd.Parameters.AddWithValue("fileId", fileId);
        cmd.Parameters.AddWithValue("schId", scheduleId);
        cmd.Parameters.AddWithValue("schName", $"Schedule {marker}");
        cmd.Parameters.AddWithValue("actId", activityId);
        cmd.Parameters.AddWithValue("actCode", $"ACT-{marker[..6]}");
        cmd.Parameters.AddWithValue("blId", baselineId);
        cmd.Parameters.AddWithValue("blNo", $"BL-{marker[..6]}");
        cmd.Parameters.AddWithValue("blName", $"Baseline {marker}");
        cmd.Parameters.AddWithValue("drId", dailyReportId);
        cmd.Parameters.AddWithValue("drNo", $"DR-{marker}");
        cmd.Parameters.AddWithValue("peId", progressEntryId);
        cmd.Parameters.AddWithValue("peNo", $"PE-{marker}");
        cmd.Parameters.AddWithValue("srId", siteRequestId);
        cmd.Parameters.AddWithValue("srNo", $"SR-{marker}");
        cmd.Parameters.AddWithValue("pcode", $"PRJ-{marker[..6]}");
        cmd.Parameters.AddWithValue("ruleCode", $"RULE_{marker[..6]}");
        cmd.Parameters.AddWithValue("excId", exceptionId);
        cmd.Parameters.AddWithValue("excKey", $"EXC-{marker}");
        await cmd.ExecuteNonQueryAsync(ct);

        return new PlanningDocsReportingSeedResult(
            documentId,
            scheduleId,
            baselineId,
            dailyReportId,
            progressEntryId,
            siteRequestId,
            exceptionId);
    }
}
