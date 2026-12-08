using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261205150000_AddWorkPackageStages")]
public sealed class AddWorkPackageStages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("work_package_stages", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                stage_no = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                weight_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("pk_work_package_stages", x => x.id);
                table.CheckConstraint("ck_work_package_stage_weight", "weight_pct > 0 AND weight_pct <= 100");
                table.CheckConstraint("ck_work_package_stage_number", "stage_no > 0");
                table.ForeignKey("fk_work_package_stages_wp", x => new { x.tenant_id, x.work_package_id },
                    principalSchema: "core", principalTable: "work_packages", principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_work_package_stages_project", x => new { x.tenant_id, x.project_id },
                    principalSchema: "core", principalTable: "projects", principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ix_work_package_stages_tenant_id_work_package_id_stage_no", "work_package_stages",
            ["tenant_id", "work_package_id", "stage_no"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "work_package_stages");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "work_package_stages");
        migrationBuilder.DropTable("work_package_stages", PlanningDbContext.Schema);
    }
}
