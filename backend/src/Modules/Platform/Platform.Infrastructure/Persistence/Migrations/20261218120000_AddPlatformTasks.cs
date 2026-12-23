using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Construction.Persistence.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-220: Platform task inbox (tasks, status history, comments, watchers, tenant number
    /// sequence) with tenant row-level security. Additive and forward-only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261218120000_AddPlatformTasks")]
    public partial class AddPlatformTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS platform.tasks (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    number text NOT NULL,
                    kind text NOT NULL DEFAULT 'manual',
                    title_code text NULL,
                    title_params jsonb NULL,
                    title_text text NULL,
                    description text NULL,
                    status text NOT NULL DEFAULT 'open'
                        CHECK (status IN ('open', 'in_progress', 'done', 'cancelled', 'snoozed')),
                    priority text NOT NULL DEFAULT 'normal'
                        CHECK (priority IN ('low', 'normal', 'high', 'urgent')),
                    due_date date NULL,
                    snoozed_until timestamptz NULL,
                    snooze_reason text NULL,
                    completed_at timestamptz NULL,
                    completed_by uuid NULL,
                    completion_note text NULL,
                    assignee_id uuid NOT NULL,
                    assigned_by uuid NULL,
                    project_id uuid NULL,
                    entity_type text NULL,
                    entity_id uuid NULL,
                    link text NULL,
                    source_key text NULL,
                    row_version integer NOT NULL DEFAULT 1,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    created_by uuid NULL,
                    updated_at timestamptz NULL,
                    updated_by uuid NULL,
                    CONSTRAINT ck_tasks_snoozed_until
                        CHECK (status <> 'snoozed' OR snoozed_until IS NOT NULL),
                    CONSTRAINT ck_tasks_source_pair
                        CHECK ((entity_type IS NULL) = (entity_id IS NULL)),
                    CONSTRAINT fk_tasks_assignee_users
                        FOREIGN KEY (tenant_id, assignee_id)
                        REFERENCES platform.users (tenant_id, id) ON DELETE RESTRICT,
                    CONSTRAINT fk_tasks_assigned_by_users
                        FOREIGN KEY (tenant_id, assigned_by)
                        REFERENCES platform.users (tenant_id, id) ON DELETE RESTRICT,
                    CONSTRAINT fk_tasks_completed_by_users
                        FOREIGN KEY (tenant_id, completed_by)
                        REFERENCES platform.users (tenant_id, id) ON DELETE RESTRICT
                );

                CREATE UNIQUE INDEX IF NOT EXISTS ux_tasks_tenant_number
                    ON platform.tasks (tenant_id, number);
                CREATE UNIQUE INDEX IF NOT EXISTS ux_tasks_tenant_source_key
                    ON platform.tasks (tenant_id, source_key)
                    WHERE source_key IS NOT NULL;
                CREATE INDEX IF NOT EXISTS ix_tasks_tenant_assignee_status_due
                    ON platform.tasks (tenant_id, assignee_id, status, due_date);
                CREATE INDEX IF NOT EXISTS ix_tasks_tenant_project_status
                    ON platform.tasks (tenant_id, project_id, status);
                CREATE INDEX IF NOT EXISTS ix_tasks_tenant_entity
                    ON platform.tasks (tenant_id, entity_type, entity_id);
                CREATE INDEX IF NOT EXISTS ix_tasks_tenant_completed
                    ON platform.tasks (tenant_id, completed_at)
                    WHERE status = 'done';
                CREATE INDEX IF NOT EXISTS ix_tasks_tenant_snoozed
                    ON platform.tasks (tenant_id, snoozed_until)
                    WHERE status = 'snoozed';

                CREATE TABLE IF NOT EXISTS platform.task_status_history (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    task_id uuid NOT NULL REFERENCES platform.tasks (id) ON DELETE CASCADE,
                    from_status text NULL,
                    to_status text NOT NULL,
                    actor_id uuid NULL,
                    note text NULL,
                    created_at timestamptz NOT NULL DEFAULT now()
                );

                CREATE INDEX IF NOT EXISTS ix_task_status_history_task
                    ON platform.task_status_history (tenant_id, task_id, created_at);

                CREATE TABLE IF NOT EXISTS platform.task_comments (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    entity_type text NOT NULL DEFAULT 'platform.task',
                    entity_id uuid NOT NULL,
                    author_id uuid NOT NULL,
                    body text NOT NULL,
                    visibility text NOT NULL DEFAULT 'internal'
                        CHECK (visibility IN ('internal', 'shared_external')),
                    row_version integer NOT NULL DEFAULT 1,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    edited_at timestamptz NULL,
                    deleted_at timestamptz NULL,
                    CONSTRAINT fk_task_comments_task
                        FOREIGN KEY (entity_id) REFERENCES platform.tasks (id) ON DELETE CASCADE,
                    CONSTRAINT fk_task_comments_author
                        FOREIGN KEY (tenant_id, author_id)
                        REFERENCES platform.users (tenant_id, id) ON DELETE RESTRICT
                );

                CREATE INDEX IF NOT EXISTS ix_task_comments_entity
                    ON platform.task_comments (tenant_id, entity_type, entity_id, created_at);

                CREATE TABLE IF NOT EXISTS platform.record_watchers (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    entity_type text NOT NULL,
                    entity_id uuid NOT NULL,
                    user_id uuid NOT NULL,
                    source text NOT NULL DEFAULT 'author',
                    created_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT ux_record_watchers_target
                        UNIQUE (tenant_id, entity_type, entity_id, user_id),
                    CONSTRAINT fk_record_watchers_user
                        FOREIGN KEY (tenant_id, user_id)
                        REFERENCES platform.users (tenant_id, id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS ix_record_watchers_entity
                    ON platform.record_watchers (tenant_id, entity_type, entity_id);

                CREATE TABLE IF NOT EXISTS platform.task_number_sequences (
                    tenant_id uuid PRIMARY KEY,
                    last_value bigint NOT NULL DEFAULT 0
                );

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM information_schema.tables
                        WHERE table_schema = 'core' AND table_name = 'projects'
                    ) AND NOT EXISTS (
                        SELECT 1
                        FROM pg_constraint c
                        JOIN pg_class t ON t.oid = c.conrelid
                        JOIN pg_namespace n ON n.oid = t.relnamespace
                        WHERE n.nspname = 'platform'
                          AND t.relname = 'tasks'
                          AND c.conname = 'fk_tasks_projects_tenant_id_project_id'
                    ) THEN
                        ALTER TABLE platform.tasks
                            ADD CONSTRAINT fk_tasks_projects_tenant_id_project_id
                            FOREIGN KEY (tenant_id, project_id)
                            REFERENCES core.projects (tenant_id, id)
                            ON DELETE RESTRICT;
                    END IF;
                END $$;
                """);

            foreach (var table in new[]
                     {
                         "tasks", "task_status_history", "task_comments", "record_watchers",
                         "task_number_sequences"
                     })
            {
                migrationBuilder.EnableTenantRowLevelSecurity("platform", table);
            }

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT USAGE ON SCHEMA platform TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.tasks TO app;
                        GRANT SELECT, INSERT ON TABLE platform.task_status_history TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.task_comments TO app;
                        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.record_watchers TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.task_number_sequences TO app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)
                VALUES
                    (gen_random_uuid(), 'platform.task.view_all', 'platform', 'task', 'view_all', 'عرض جميع المهام', 'View All Tasks', 'View all tasks within visible projects', false, true, false, 'starter', 'R1', NULL, now()),
                    (gen_random_uuid(), 'platform.task.create', 'platform', 'task', 'create', 'إنشاء مهمة', 'Create Task', 'Create manual tasks', false, true, false, 'starter', 'R1', NULL, now()),
                    (gen_random_uuid(), 'platform.task.manage', 'platform', 'task', 'manage', 'إدارة المهام', 'Manage Tasks', 'Manage, reassign and cancel tasks', false, true, false, 'starter', 'R1', NULL, now()),
                    (gen_random_uuid(), 'platform.comment.create', 'platform', 'comment', 'create', 'إضافة تعليق', 'Create Comment', 'Post comments and mentions on accessible records', false, false, false, 'starter', 'R1', NULL, now()),
                    (gen_random_uuid(), 'platform.comment.moderate', 'platform', 'comment', 'moderate', 'الإشراف على التعليقات', 'Moderate Comments', 'Moderate and remove comments on accessible records', false, false, false, 'starter', 'R1', NULL, now())
                ON CONFLICT (code) DO UPDATE SET
                    module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action,
                    name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en,
                    description = EXCLUDED.description, is_project_scoped = EXCLUDED.is_project_scoped;

                INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)
                SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, 'all', now()
                FROM (VALUES
                    ('tenant_admin', 'platform.task.view_all'),
                    ('project_manager', 'platform.task.view_all'),
                    ('tenant_admin', 'platform.task.create'),
                    ('owner_executive', 'platform.task.create'),
                    ('project_manager', 'platform.task.create'),
                    ('superintendent', 'platform.task.create'),
                    ('procurement_officer', 'platform.task.create'),
                    ('finance_controller', 'platform.task.create'),
                    ('cost_qs_engineer', 'platform.task.create'),
                    ('contracts_manager', 'platform.task.create'),
                    ('document_controller', 'platform.task.create'),
                    ('qa_qc_engineer', 'platform.task.create'),
                    ('safety_officer', 'platform.task.create'),
                    ('estimator', 'platform.task.create'),
                    ('tenant_admin', 'platform.task.manage'),
                    ('project_manager', 'platform.task.manage'),
                    ('tenant_admin', 'platform.comment.create'),
                    ('owner_executive', 'platform.comment.create'),
                    ('project_manager', 'platform.comment.create'),
                    ('superintendent', 'platform.comment.create'),
                    ('foreman', 'platform.comment.create'),
                    ('procurement_officer', 'platform.comment.create'),
                    ('finance_controller', 'platform.comment.create'),
                    ('cost_qs_engineer', 'platform.comment.create'),
                    ('contracts_manager', 'platform.comment.create'),
                    ('document_controller', 'platform.comment.create'),
                    ('qa_qc_engineer', 'platform.comment.create'),
                    ('safety_officer', 'platform.comment.create'),
                    ('estimator', 'platform.comment.create'),
                    ('tenant_admin', 'platform.comment.moderate'),
                    ('project_manager', 'platform.comment.moderate')
                ) AS v(role_code, permission_code)
                JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'
                JOIN platform.permissions p ON p.code = v.permission_code
                ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS platform.record_watchers;
                DROP TABLE IF EXISTS platform.task_comments;
                DROP TABLE IF EXISTS platform.task_status_history;
                DROP TABLE IF EXISTS platform.tasks;
                DROP TABLE IF EXISTS platform.task_number_sequences;
                """);
        }
    }
}
