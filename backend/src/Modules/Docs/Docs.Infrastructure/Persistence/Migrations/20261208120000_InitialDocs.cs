using Construction.Docs.Infrastructure.Persistence;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Docs.Infrastructure.Persistence.Migrations;

[DbContext(typeof(DocsDbContext))]
[Migration("20261208120000_InitialDocs")]
public sealed class InitialDocs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(DocsDbContext.Schema);
        migrationBuilder.CreateTable(
            name: "documents", schema: DocsDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                title_ar = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                title_en = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                discipline_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                party_id = table.Column<Guid>(type: "uuid", nullable: true),
                external_ref = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                current_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_documents", x => x.id);
                table.UniqueConstraint("ak_documents_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_documents_status", "status IN ('uploaded','approved','approved_with_comments','rejected','superseded','void')");
            });

        migrationBuilder.CreateTable(
            name: "document_revisions", schema: DocsDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                revision_no = table.Column<int>(type: "integer", nullable: false),
                revision_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                file_id = table.Column<Guid>(type: "uuid", nullable: false),
                content_sha256 = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                issue_date = table.Column<DateOnly>(type: "date", nullable: true),
                received_date = table.Column<DateOnly>(type: "date", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_current = table.Column<bool>(type: "boolean", nullable: false),
                supersedes_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                superseded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                change_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                decision_code = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                decision_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_revisions", x => x.id);
                table.UniqueConstraint("ak_document_revisions_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_document_revisions_status", "status IN ('uploaded','approved','approved_with_comments','rejected','superseded')");
                table.CheckConstraint("ck_document_revisions_no_positive", "revision_no >= 1");
                table.ForeignKey(name: "fk_document_revisions_documents", columns: x => new { x.tenant_id, x.document_id },
                    principalSchema: DocsDbContext.Schema, principalTable: "documents",
                    principalColumns: ["tenant_id", "id"], onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_links", schema: DocsDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                link_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                target_module = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_links", x => x.id);
                table.ForeignKey(name: "fk_document_links_documents", columns: x => new { x.tenant_id, x.document_id },
                    principalSchema: DocsDbContext.Schema, principalTable: "documents",
                    principalColumns: ["tenant_id", "id"], onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(name: "ix_documents_tenant_id_project_id_status_updated_at", table: "documents",
            columns: ["tenant_id", "project_id", "status", "updated_at"], schema: DocsDbContext.Schema);
        migrationBuilder.CreateIndex(name: "ux_documents_external_ref", table: "documents",
            columns: ["tenant_id", "project_id", "external_ref"], schema: DocsDbContext.Schema,
            unique: true, filter: "external_ref IS NOT NULL");
        migrationBuilder.CreateIndex(name: "ux_document_revisions_number", table: "document_revisions",
            columns: ["tenant_id", "document_id", "revision_no"], schema: DocsDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex(name: "ux_document_revisions_label", table: "document_revisions",
            columns: ["tenant_id", "document_id", "revision_label"], schema: DocsDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex(name: "ux_document_revisions_file", table: "document_revisions",
            columns: ["tenant_id", "document_id", "file_id"], schema: DocsDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex(name: "ux_document_links_target", table: "document_links",
            columns: ["tenant_id", "document_id", "link_type", "target_module", "target_id"], schema: DocsDbContext.Schema, unique: true);

        migrationBuilder.EnableTenantRowLevelSecurity(DocsDbContext.Schema, "documents");
        migrationBuilder.EnableTenantRowLevelSecurity(DocsDbContext.Schema, "document_revisions");
        migrationBuilder.EnableTenantRowLevelSecurity(DocsDbContext.Schema, "document_links");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "document_links", schema: DocsDbContext.Schema);
        migrationBuilder.DropTable(name: "document_revisions", schema: DocsDbContext.Schema);
        migrationBuilder.DropTable(name: "documents", schema: DocsDbContext.Schema);
    }
}
