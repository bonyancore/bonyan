using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignProjectsWithTicketPlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "address",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "city",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "consultant_party_id",
                schema: "core",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contract_type",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "contract_value_amount",
                schema: "core",
                table: "projects",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "contract_value_includes_vat",
                schema: "core",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "country_code",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: false,
                defaultValue: "EG");

            migrationBuilder.AddColumn<string>(
                name: "current_setup_step",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: false,
                defaultValue: "details");

            migrationBuilder.AddColumn<Guid>(
                name: "go_live_override_by",
                schema: "core",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "go_live_override_reason",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "governorate",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "gross_floor_area_m2",
                schema: "core",
                table: "projects",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "latitude",
                schema: "core",
                table: "projects",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "longitude",
                schema: "core",
                table: "projects",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "site_roles_see_costs",
                schema: "core",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "site_timezone",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: false,
                defaultValue: "Africa/Cairo");

            migrationBuilder.AddColumn<Guid>(
                name: "trade_template_id",
                schema: "core",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "vat_tax_code_id",
                schema: "core",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_projects_contract_type",
                schema: "core",
                table: "projects",
                sql: "contract_type IS NULL OR contract_type IN ('lump_sum','remeasurable','cost_plus','design_build','other')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_projects_contract_value",
                schema: "core",
                table: "projects",
                sql: "contract_value_amount IS NULL OR contract_value_amount >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_projects_current_setup_step",
                schema: "core",
                table: "projects",
                sql: "current_setup_step IN ('details','template','boq_budget','schedule','team','review')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_projects_origin_id",
                schema: "core",
                table: "projects",
                sql: "origin_type <> 'manual' OR origin_id IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_projects_contract_type",
                schema: "core",
                table: "projects");

            migrationBuilder.DropCheckConstraint(
                name: "ck_projects_contract_value",
                schema: "core",
                table: "projects");

            migrationBuilder.DropCheckConstraint(
                name: "ck_projects_current_setup_step",
                schema: "core",
                table: "projects");

            migrationBuilder.DropCheckConstraint(
                name: "ck_projects_origin_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "address",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "city",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "consultant_party_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "contract_type",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "contract_value_amount",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "contract_value_includes_vat",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "country_code",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "current_setup_step",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "go_live_override_by",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "go_live_override_reason",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "governorate",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "gross_floor_area_m2",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "latitude",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "longitude",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "site_roles_see_costs",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "site_timezone",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "trade_template_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "vat_tax_code_id",
                schema: "core",
                table: "projects");
        }
    }
}
