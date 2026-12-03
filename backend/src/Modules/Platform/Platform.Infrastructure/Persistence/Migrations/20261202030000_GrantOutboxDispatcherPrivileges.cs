using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forward additive migration provisioning least-privilege grants and the table-scoped
    /// <c>outbox_dispatcher_claim</c> permissive RLS policy for <c>cc_outbox_dispatcher</c>
    /// per RFC 0001 (<c>docs/rfc/0001-outbox-dispatcher-role.md</c>).
    /// Preserves <c>ENABLE/FORCE ROW LEVEL SECURITY</c>, leaves <c>tenant_isolation</c> untouched,
    /// and never grants <c>BYPASSRLS</c>, superuser, schema <c>CREATE</c>, or access to any
    /// tenant business table.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261202030000_GrantOutboxDispatcherPrivileges")]
    public partial class GrantOutboxDispatcherPrivileges : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                        GRANT USAGE ON SCHEMA platform TO cc_outbox_dispatcher;
                        GRANT SELECT, UPDATE ON TABLE platform.outbox TO cc_outbox_dispatcher;

                        IF to_regclass('platform.outbox_dead') IS NOT NULL THEN
                            GRANT INSERT ON TABLE platform.outbox_dead TO cc_outbox_dispatcher;
                        END IF;

                        DROP POLICY IF EXISTS outbox_dispatcher_claim ON platform.outbox;
                        CREATE POLICY outbox_dispatcher_claim
                            ON platform.outbox
                            AS PERMISSIVE
                            FOR ALL
                            TO cc_outbox_dispatcher
                            USING (true)
                            WITH CHECK (true);
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                        DROP POLICY IF EXISTS outbox_dispatcher_claim ON platform.outbox;

                        IF to_regclass('platform.outbox_dead') IS NOT NULL THEN
                            REVOKE INSERT ON TABLE platform.outbox_dead FROM cc_outbox_dispatcher;
                        END IF;

                        REVOKE SELECT, UPDATE ON TABLE platform.outbox FROM cc_outbox_dispatcher;
                        REVOKE USAGE ON SCHEMA platform FROM cc_outbox_dispatcher;
                    END IF;
                END $$;
                """);
        }
    }
}

