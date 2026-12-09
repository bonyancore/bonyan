using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTradesAndSetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_readiness_checks",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_key = table.Column<string>(type: "text", nullable: false),
                    provider = table.Column<string>(type: "text", nullable: false),
                    step_key = table.Column<string>(type: "text", nullable: false),
                    severity = table.Column<string>(type: "text", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false),
                    message_code = table.Column<string>(type: "text", nullable: false),
                    @params = table.Column<string>(name: "params", type: "jsonb", nullable: false),
                    evaluated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_readiness_checks", x => x.id);
                    table.CheckConstraint("ck_project_readiness_checks_result", "result IN ('pass','fail','not_applicable')");
                    table.CheckConstraint("ck_project_readiness_checks_severity", "severity IN ('blocker','warning')");
                    table.ForeignKey(
                        name: "fk_project_readiness_checks_projects_tenant_id_project_id",
                        columns: x => new { x.tenant_id, x.project_id },
                        principalSchema: "core",
                        principalTable: "projects",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_setup_steps",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step_key = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    skip_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_setup_steps", x => x.id);
                    table.CheckConstraint("ck_project_setup_steps_key", "step_key IN ('details','template','boq_budget','schedule','team','review')");
                    table.CheckConstraint("ck_project_setup_steps_skip_reason", "status <> 'skipped' OR skip_reason IS NOT NULL");
                    table.CheckConstraint("ck_project_setup_steps_status", "status IN ('not_started','in_progress','complete','skipped')");
                    table.ForeignKey(
                        name: "fk_project_setup_steps_projects_tenant_id_project_id",
                        columns: x => new { x.tenant_id, x.project_id },
                        principalSchema: "core",
                        principalTable: "projects",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trade_templates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    project_type = table.Column<string>(type: "text", nullable: true),
                    description_ar = table.Column<string>(type: "text", nullable: true),
                    description_en = table.Column<string>(type: "text", nullable: true),
                    is_system = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    seed_key = table.Column<string>(type: "text", nullable: true),
                    is_customized = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_templates", x => x.id);
                    table.UniqueConstraint("ak_trade_templates_tenant_id_id", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "trades",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    primary_unit_code = table.Column<string>(type: "text", nullable: false),
                    second_unit_code = table.Column<string>(type: "text", nullable: true),
                    default_progress_method = table.Column<string>(type: "text", nullable: false),
                    is_optional = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    seed_key = table.Column<string>(type: "text", nullable: true),
                    is_customized = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trades", x => x.id);
                    table.UniqueConstraint("ak_trades_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_trades_progress_method", "default_progress_method IN ('quantity','stage','milestone')");
                    table.ForeignKey(
                        name: "fk_trades_units_tenant_id_primary_unit_code",
                        columns: x => new { x.tenant_id, x.primary_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trades_units_tenant_id_second_unit_code",
                        columns: x => new { x.tenant_id, x.second_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_applied_templates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    applied_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_wp_count = table.Column<int>(type: "integer", nullable: false),
                    skipped_wp_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_applied_templates", x => x.id);
                    table.ForeignKey(
                        name: "fk_project_applied_templates_projects_tenant_id_project_id",
                        columns: x => new { x.tenant_id, x.project_id },
                        principalSchema: "core",
                        principalTable: "projects",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_applied_templates_trade_templates_tenant_id_templat",
                        columns: x => new { x.tenant_id, x.template_id },
                        principalSchema: "core",
                        principalTable: "trade_templates",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trade_template_items",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: false),
                    include_by_default = table.Column<bool>(type: "boolean", nullable: false),
                    progress_method_override = table.Column<string>(type: "text", nullable: true),
                    cost_code_mode = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_template_items", x => x.id);
                    table.CheckConstraint("ck_trade_template_items_cost_code_mode", "cost_code_mode IN ('trade_defaults','none')");
                    table.CheckConstraint("ck_trade_template_items_progress_method", "progress_method_override IS NULL OR progress_method_override IN ('quantity','stage','milestone')");
                    table.CheckConstraint("ck_trade_template_items_scope", "scope IN ('project','per_building','per_floor','per_zone_type_area')");
                    table.ForeignKey(
                        name: "fk_trade_template_items_trade_templates_tenant_id_template_id",
                        columns: x => new { x.tenant_id, x.template_id },
                        principalSchema: "core",
                        principalTable: "trade_templates",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_trade_template_items_trades_tenant_id_trade_id",
                        columns: x => new { x.tenant_id, x.trade_id },
                        principalSchema: "core",
                        principalTable: "trades",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_project_applied_templates_tenant_id_project_id_applied_at",
                schema: "core",
                table: "project_applied_templates",
                columns: new[] { "tenant_id", "project_id", "applied_at" });

            migrationBuilder.CreateIndex(
                name: "ix_project_applied_templates_tenant_id_template_id",
                schema: "core",
                table: "project_applied_templates",
                columns: new[] { "tenant_id", "template_id" });

            migrationBuilder.CreateIndex(
                name: "ux_project_readiness_checks_tenant_project_key",
                schema: "core",
                table: "project_readiness_checks",
                columns: new[] { "tenant_id", "project_id", "check_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_project_setup_steps_tenant_project_step",
                schema: "core",
                table: "project_setup_steps",
                columns: new[] { "tenant_id", "project_id", "step_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trade_template_items_tenant_id_trade_id",
                schema: "core",
                table: "trade_template_items",
                columns: new[] { "tenant_id", "trade_id" });

            migrationBuilder.CreateIndex(
                name: "ux_trade_template_items_tenant_template_trade",
                schema: "core",
                table: "trade_template_items",
                columns: new[] { "tenant_id", "template_id", "trade_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_trade_templates_tenant_code",
                schema: "core",
                table: "trade_templates",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trades_tenant_id_primary_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "primary_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_trades_tenant_id_second_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "second_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ux_trades_tenant_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("core", "trades");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "trade_templates");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "trade_template_items");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "project_applied_templates");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "project_setup_steps");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "project_readiness_checks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "trades");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "trade_templates");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "trade_template_items");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "project_applied_templates");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "project_setup_steps");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "project_readiness_checks");

            migrationBuilder.DropTable(
                name: "project_applied_templates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "project_readiness_checks",
                schema: "core");

            migrationBuilder.DropTable(
                name: "project_setup_steps",
                schema: "core");

            migrationBuilder.DropTable(
                name: "trade_template_items",
                schema: "core");

            migrationBuilder.DropTable(
                name: "trade_templates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "trades",
                schema: "core");
        }
    }
}
