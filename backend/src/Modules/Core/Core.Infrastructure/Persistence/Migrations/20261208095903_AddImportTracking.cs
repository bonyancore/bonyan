using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImportTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "import_batch_id",
                schema: "core",
                table: "units",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "core",
                table: "units",
                type: "text",
                nullable: false,
                defaultValue: "ui");

            migrationBuilder.AddColumn<Guid>(
                name: "import_batch_id",
                schema: "core",
                table: "parties",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "core",
                table: "parties",
                type: "text",
                nullable: false,
                defaultValue: "ui");

            migrationBuilder.AddColumn<Guid>(
                name: "import_batch_id",
                schema: "core",
                table: "materials",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "core",
                table: "materials",
                type: "text",
                nullable: false,
                defaultValue: "ui");

            migrationBuilder.AddColumn<Guid>(
                name: "import_batch_id",
                schema: "core",
                table: "cost_codes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "core",
                table: "cost_codes",
                type: "text",
                nullable: false,
                defaultValue: "ui");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "import_batch_id",
                schema: "core",
                table: "units");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "core",
                table: "units");

            migrationBuilder.DropColumn(
                name: "import_batch_id",
                schema: "core",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "core",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "import_batch_id",
                schema: "core",
                table: "materials");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "core",
                table: "materials");

            migrationBuilder.DropColumn(
                name: "import_batch_id",
                schema: "core",
                table: "cost_codes");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "core",
                table: "cost_codes");
        }
    }
}
