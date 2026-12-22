using Construction.Closeout.Infrastructure.Persistence;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Closeout.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CloseoutDbContext))]
[Migration("20261223100000_InitialCloseout")]
public sealed class InitialCloseout : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(CloseoutDbContext.Schema);
        migrationBuilder.CreateTable(
            name: "punch_items",
            schema: CloseoutDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                punch_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                is_critical = table.Column<bool>(type: "boolean", nullable: false),
                phase = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                closure_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_punch_items", x => x.id);
                table.UniqueConstraint("ak_punch_items_tenant_id_id", x => new { x.tenant_id, x.id });
                table.UniqueConstraint("ak_punch_items_tenant_id_punch_no", x => new { x.tenant_id, x.punch_no });
                table.CheckConstraint("ck_punch_items_severity", "severity IN ('low','medium','high')");
                table.CheckConstraint("ck_punch_items_phase", "phase IN ('pre_handover','dlp','final_inspection')");
                table.CheckConstraint("ck_punch_items_status", "status IN ('open','closed')");
            });

        migrationBuilder.CreateIndex(
            name: "ix_punch_items_tenant_id_project_id_phase_status",
            schema: CloseoutDbContext.Schema,
            table: "punch_items",
            columns: ["tenant_id", "project_id", "phase", "status"]);

        migrationBuilder.EnableTenantRowLevelSecurity(CloseoutDbContext.Schema, "punch_items");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "punch_items", schema: CloseoutDbContext.Schema);
    }
}
