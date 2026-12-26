using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-216a: multi-step approval chains. Adds ordered step rule modes (<c>any</c>, <c>all</c>,
    /// <c>n_of</c>), per-instance active step tracking and the record number snapshot. The existing
    /// approval tables already have forced tenant RLS; this migration adds no new tenant-scoped table.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261226000000_ExtendApprovalsMultiStep")]
    public partial class ExtendApprovalsMultiStep : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE platform.approval_policy_steps
                    ADD COLUMN IF NOT EXISTS rule_mode text NOT NULL DEFAULT 'any',
                    ADD COLUMN IF NOT EXISTS n_of int NULL;

                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_rule_mode;
                ALTER TABLE platform.approval_policy_steps
                    ADD CONSTRAINT ck_approval_policy_steps_rule_mode
                    CHECK (rule_mode IN ('any', 'all', 'n_of'));
                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_n_of;
                ALTER TABLE platform.approval_policy_steps
                    ADD CONSTRAINT ck_approval_policy_steps_n_of
                    CHECK ((rule_mode = 'n_of' AND n_of IS NOT NULL AND n_of >= 1)
                        OR (rule_mode <> 'n_of' AND n_of IS NULL));

                ALTER TABLE platform.approval_instances
                    ADD COLUMN IF NOT EXISTS current_step int NOT NULL DEFAULT 1,
                    ADD COLUMN IF NOT EXISTS record_number text NULL;

                ALTER TABLE platform.approval_instances
                    DROP CONSTRAINT IF EXISTS ck_approval_instances_current_step;
                ALTER TABLE platform.approval_instances
                    ADD CONSTRAINT ck_approval_instances_current_step
                    CHECK (current_step >= 1);

                ALTER TABLE platform.approval_steps
                    ADD COLUMN IF NOT EXISTS rule_mode text NOT NULL DEFAULT 'any',
                    ADD COLUMN IF NOT EXISTS n_of int NULL;

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS approval_steps_status_check;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT approval_steps_status_check
                    CHECK (status IN ('waiting', 'pending', 'approved', 'rejected', 'returned'));
                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_rule_mode;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT ck_approval_steps_rule_mode
                    CHECK (rule_mode IN ('any', 'all', 'n_of'));
                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_n_of;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT ck_approval_steps_n_of
                    CHECK ((rule_mode = 'n_of' AND n_of IS NOT NULL AND n_of >= 1)
                        OR (rule_mode <> 'n_of' AND n_of IS NULL));

                CREATE UNIQUE INDEX IF NOT EXISTS ux_approval_decisions_step_actor
                    ON platform.approval_decisions (tenant_id, step_id, actor_id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS platform.ux_approval_decisions_step_actor;

                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_n_of;
                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_steps_rule_mode;
                ALTER TABLE platform.approval_steps
                    DROP CONSTRAINT IF EXISTS approval_steps_status_check;
                ALTER TABLE platform.approval_steps
                    ADD CONSTRAINT approval_steps_status_check
                    CHECK (status IN ('pending', 'approved', 'rejected', 'returned'));
                ALTER TABLE platform.approval_steps
                    DROP COLUMN IF EXISTS n_of,
                    DROP COLUMN IF EXISTS rule_mode;

                ALTER TABLE platform.approval_instances
                    DROP CONSTRAINT IF EXISTS ck_approval_instances_current_step;
                ALTER TABLE platform.approval_instances
                    DROP COLUMN IF EXISTS record_number,
                    DROP COLUMN IF EXISTS current_step;

                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_n_of;
                ALTER TABLE platform.approval_policy_steps
                    DROP CONSTRAINT IF EXISTS ck_approval_policy_steps_rule_mode;
                ALTER TABLE platform.approval_policy_steps
                    DROP COLUMN IF EXISTS n_of,
                    DROP COLUMN IF EXISTS rule_mode;
                """);
        }
    }
}
