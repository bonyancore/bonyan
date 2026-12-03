using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261202190000_GrantOutboxDispatcherRole")]
public partial class GrantOutboxDispatcherRole : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                    GRANT USAGE ON SCHEMA platform TO cc_outbox_dispatcher;
                    GRANT SELECT, UPDATE ON platform.outbox TO cc_outbox_dispatcher;
                    GRANT INSERT ON platform.outbox_dead TO cc_outbox_dispatcher;

                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_policies
                        WHERE schemaname = 'platform'
                          AND tablename = 'outbox'
                          AND policyname = 'outbox_dispatcher_claim'
                    ) THEN
                        CREATE POLICY outbox_dispatcher_claim ON platform.outbox
                            FOR ALL
                            TO cc_outbox_dispatcher
                            USING (true)
                            WITH CHECK (true);
                    END IF;
                END IF;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                    DROP POLICY IF EXISTS outbox_dispatcher_claim ON platform.outbox;
                    REVOKE INSERT ON platform.outbox_dead FROM cc_outbox_dispatcher;
                    REVOKE SELECT, UPDATE ON platform.outbox FROM cc_outbox_dispatcher;
                    REVOKE USAGE ON SCHEMA platform FROM cc_outbox_dispatcher;
                END IF;
            END $$;
            """);
    }
}
