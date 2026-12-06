using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "import_batches",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    import_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_label = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mapping = table.Column<string>(type: "jsonb", nullable: true),
                    options = table.Column<string>(type: "jsonb", nullable: true),
                    rows_total = table.Column<int>(type: "integer", nullable: false),
                    rows_ok = table.Column<int>(type: "integer", nullable: false),
                    rows_error = table.Column<int>(type: "integer", nullable: false),
                    rows_warning = table.Column<int>(type: "integer", nullable: false),
                    rows_committed = table.Column<int>(type: "integer", nullable: false),
                    verification_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    committed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error_report_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    committed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_batches", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_row_errors",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_no = table.Column<int>(type: "integer", nullable: false),
                    column_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    severity = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    @params = table.Column<string>(name: "params", type: "jsonb", nullable: true),
                    message_ar = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    message_en = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_row_errors", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_rows",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_no = table.Column<int>(type: "integer", nullable: false),
                    raw = table.Column<string>(type: "jsonb", nullable: false),
                    parsed = table.Column<string>(type: "jsonb", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_rows", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_types",
                schema: "platform",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    owner_module = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    permission_code = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    columns = table.Column<string>(type: "jsonb", nullable: false),
                    supports_skip_errors = table.Column<bool>(type: "boolean", nullable: false),
                    max_rows = table.Column<int>(type: "integer", nullable: false),
                    requires_second_verification = table.Column<bool>(type: "boolean", nullable: false),
                    template_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_types", x => x.code);
                });

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_tenant_status",
                schema: "platform",
                table: "import_batches",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_tenant_type_created",
                schema: "platform",
                table: "import_batches",
                columns: new[] { "tenant_id", "import_type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_import_batches_tenant_number",
                schema: "platform",
                table: "import_batches",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_import_row_errors_batch_row",
                schema: "platform",
                table: "import_row_errors",
                columns: new[] { "batch_id", "row_no" });

            migrationBuilder.CreateIndex(
                name: "ix_import_rows_tenant_batch",
                schema: "platform",
                table: "import_rows",
                columns: new[] { "tenant_id", "batch_id" });

            migrationBuilder.CreateIndex(
                name: "ux_import_rows_batch_row",
                schema: "platform",
                table: "import_rows",
                columns: new[] { "batch_id", "row_no" },
                unique: true);

            // Forced RLS on the three tenant tables, exactly like the rest of platform: a session without
            // app.tenant_id sees nothing (fail closed). The type registry is global, so app may read it
            // and the synchroniser may upsert it, but nothing can delete a type row.
            migrationBuilder.Sql("""
                ALTER TABLE platform.import_batches ENABLE ROW LEVEL SECURITY;
                ALTER TABLE platform.import_batches FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON platform.import_batches
                  USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
                  WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);

                ALTER TABLE platform.import_rows ENABLE ROW LEVEL SECURITY;
                ALTER TABLE platform.import_rows FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON platform.import_rows
                  USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
                  WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);

                ALTER TABLE platform.import_row_errors ENABLE ROW LEVEL SECURITY;
                ALTER TABLE platform.import_row_errors FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON platform.import_row_errors
                  USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
                  WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);

                GRANT SELECT, INSERT, UPDATE ON platform.import_types TO app;
                REVOKE DELETE, TRUNCATE ON platform.import_types FROM app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_batches",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "import_row_errors",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "import_rows",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "import_types",
                schema: "platform");
        }
    }
}
