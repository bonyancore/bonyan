using Construction.Persistence.Migrations;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-216b: approval delegations, return/reassign/cancel decision actions and per-step
    /// reminder/escalation policy snapshots. Adds one new tenant-scoped table with forced RLS
    /// and grants for role <c>app</c>; existing approval tables gain additive columns.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261226010000_AddApprovalDelegationsEscalationActions")]
    public partial class AddApprovalDelegationsEscalationActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS platform.approval_delegations (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    delegator_id uuid NOT NULL,
                    delegate_id uuid NOT NULL,
                    starts_at timestamptz NOT NULL,
                    ends_at timestamptz NULL,
                    scope text NULL,
                    revoked_at timestamptz NULL,
                    revoked_by uuid NULL,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT ck_approval_delegations_not_self CHECK (delegator_id <> delegate_id),
                    CONSTRAINT ck_approval_delegations_window
                        CHECK (ends_at IS NULL OR ends_at > starts_at)
                );

                CREATE INDEX IF NOT EXISTS ix_approval_delegations_delegate
                    ON platform.approval_delegations (tenant_id, delegate_id)
                    WHERE revoked_at IS NULL;
                CREATE INDEX IF NOT EXISTS ix_approval_delegations_delegator
                    ON platform.approval_delegations (tenant_id, delegator_id);

                DO $$
                BEGIN
                    IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        GRANT USAGE ON SCHEMA platform TO app;
                        GRANT SELECT, INSERT, UPDATE ON platform.approval_delegations TO app;
                    END IF;
                END $$;

                ALTER TABLE platform.approval_policy_steps
                    ADD COLUMN IF NOT EXISTS timeout_hours int NULL,
                    ADD COLUMN IF NOT EXISTS escalation_approver_ids uuid[] NULL;

                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_timeout_hours;
                ALTER TABLE platform.approval_policy_steps
                    ADD CONSTRAINT ck_approval_policy_steps_timeout_hours
                    CHECK (timeout_hours IS NULL OR timeout_hours > 0);

                ALTER TABLE platform.approval_steps
                    ADD COLUMN IF NOT EXISTS timeout_hours int NULL,
                    ADD COLUMN IF NOT EXISTS escalation_approver_ids uuid[] NULL,
                    ADD COLUMN IF NOT EXISTS activated_at timestamptz NULL,
                    ADD COLUMN IF NOT EXISTS reminded_at timestamptz NULL,
                    ADD COLUMN IF NOT EXISTS escalated_at timestamptz NULL;

                UPDATE platform.approval_steps
                SET activated_at = COALESCE(activated_at, decided_at, now())
                WHERE activated_at IS NULL;

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_timeout_hours;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT ck_approval_steps_timeout_hours
                    CHECK (timeout_hours IS NULL OR timeout_hours > 0);

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS approval_steps_status_check;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT approval_steps_status_check
                    CHECK (status IN ('waiting', 'pending', 'approved', 'rejected', 'returned', 'cancelled'));

                ALTER TABLE platform.approval_decisions
                    DROP CONSTRAINT IF EXISTS approval_decisions_action_check;
                ALTER TABLE platform.approval_decisions
                    DROP CONSTRAINT IF EXISTS ck_approval_decisions_action;
                ALTER TABLE platform.approval_decisions
                    ADD CONSTRAINT ck_approval_decisions_action
                    CHECK (action IN ('approve', 'reject', 'return', 'reassign', 'cancel'));

                DROP INDEX IF EXISTS platform.ux_approval_decisions_step_actor;
                CREATE UNIQUE INDEX IF NOT EXISTS ux_approval_decisions_step_actor
                    ON platform.approval_decisions (tenant_id, step_id, actor_id)
                    WHERE action IN ('approve', 'reject');
                """);

            migrationBuilder.EnableTenantRowLevelSecurity("platform", "approval_delegations");

            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'approval.reminder', 'en', 'in_app', 1, 'active',
                     'Approval overdue reminder',
                     'Approval for {{recordType}} {{recordNumber}} ({{amount}} {{currency}}) is overdue.',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.reminder', 'ar', 'in_app', 1, 'active',
                     'تذكير بتأخر الموافقة',
                     'الموافقة على {{recordType}} {{recordNumber}} ({{amount}} {{currency}}) متأخرة.',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.escalation', 'en', 'in_app', 1, 'active',
                     'Approval escalated',
                     'Approval for {{recordType}} {{recordNumber}} ({{amount}} {{currency}}) has been escalated.',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.escalation', 'ar', 'in_app', 1, 'active',
                     'تم تصعيد الموافقة',
                     'تم تصعيد الموافقة على {{recordType}} {{recordNumber}} ({{amount}} {{currency}}).',
                     'approval', true)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL
                  AND code IN ('approval.reminder', 'approval.escalation');

                DROP INDEX IF EXISTS platform.ux_approval_decisions_step_actor;
                CREATE UNIQUE INDEX IF NOT EXISTS ux_approval_decisions_step_actor
                    ON platform.approval_decisions (tenant_id, step_id, actor_id);

                ALTER TABLE platform.approval_decisions
                    DROP CONSTRAINT IF EXISTS ck_approval_decisions_action;
                ALTER TABLE platform.approval_decisions
                    ADD CONSTRAINT approval_decisions_action_check
                    CHECK (action IN ('approve', 'reject', 'return'));

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS approval_steps_status_check;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT approval_steps_status_check
                    CHECK (status IN ('waiting', 'pending', 'approved', 'rejected', 'returned'));

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_timeout_hours;
                ALTER TABLE platform.approval_steps
                    DROP COLUMN IF EXISTS escalated_at,
                    DROP COLUMN IF EXISTS reminded_at,
                    DROP COLUMN IF EXISTS activated_at,
                    DROP COLUMN IF EXISTS escalation_approver_ids,
                    DROP COLUMN IF EXISTS timeout_hours;

                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_timeout_hours;
                ALTER TABLE platform.approval_policy_steps
                    DROP COLUMN IF EXISTS escalation_approver_ids,
                    DROP COLUMN IF EXISTS timeout_hours;

                DROP TABLE IF EXISTS platform.approval_delegations;
                """);
        }
    }
}
