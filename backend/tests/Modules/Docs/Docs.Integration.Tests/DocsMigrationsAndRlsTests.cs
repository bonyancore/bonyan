using Npgsql;
using Xunit;

namespace Construction.Docs.Integration.Tests;

public sealed class DocsMigrationsAndRlsTests(DocsPostgresFixture fixture)
    : IClassFixture<DocsPostgresFixture>
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Migrations_CreateTablesAndEnableForcedRls()
    {
        if (!fixture.Enabled) return;
        await using var conn = await fixture.OpenAdminAsync();

        foreach (var table in new[] { "documents", "document_revisions", "document_links" })
        {
            await using var exists = conn.CreateCommand();
            exists.CommandText = """
                SELECT c.relrowsecurity, c.relforcerowsecurity
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'docs' AND c.relname = @table;
                """;
            exists.Parameters.AddWithValue("table", table);
            await using var reader = await exists.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"docs.{table} must exist");
            Assert.True(reader.GetBoolean(0), $"docs.{table} must enable RLS");
            Assert.True(reader.GetBoolean(1), $"docs.{table} must force RLS");
        }
    }

    [Fact]
    public async Task Rls_DocumentsRevisionsAndLinks_IsolateTenantsAndRejectCrossTenantWrites()
    {
        if (!fixture.Enabled) return;

        var docA = Guid.NewGuid();
        var docB = Guid.NewGuid();
        var revA = Guid.NewGuid();
        var revB = Guid.NewGuid();
        var linkA = Guid.NewGuid();
        var linkB = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await using (var admin = await fixture.OpenAdminAsync())
        {
            await using var seed = admin.CreateCommand();
            seed.CommandText = """
                INSERT INTO docs.documents
                    (id, tenant_id, project_id, document_type_code, title_ar, title_en, discipline_code,
                     work_package_id, party_id, external_ref, status, current_revision_id, created_at, created_by,
                     updated_at, updated_by)
                VALUES
                    (@docA, @tenantA, @projectA, 'drawing', 'مستند أ', NULL, NULL, NULL, NULL, 'A-1', 'uploaded', NULL, now(), @actor, now(), @actor),
                    (@docB, @tenantB, @projectB, 'drawing', 'مستند ب', NULL, NULL, NULL, NULL, 'B-1', 'uploaded', NULL, now(), @actor, now(), @actor);

                INSERT INTO docs.document_revisions
                    (id, tenant_id, document_id, revision_no, revision_label, file_id, content_sha256, issue_date,
                     received_date, status, is_current, supersedes_revision_id, superseded_at, change_note,
                     decision_code, decision_note, decided_at, decided_by, created_at, created_by, updated_at, updated_by)
                VALUES
                    (@revA, @tenantA, @docA, 1, 'A', @fileA, NULL, NULL, @today, 'uploaded', true, NULL, NULL, NULL, NULL, NULL, NULL, NULL, now(), @actor, now(), @actor),
                    (@revB, @tenantB, @docB, 1, 'A', @fileB, NULL, NULL, @today, 'uploaded', true, NULL, NULL, NULL, NULL, NULL, NULL, NULL, now(), @actor, now(), @actor);

                INSERT INTO docs.document_links
                    (id, tenant_id, document_id, link_type, target_module, target_id, created_at, created_by, updated_at, updated_by)
                VALUES
                    (@linkA, @tenantA, @docA, 'attachment', 'procurement', @targetA, now(), @actor, now(), @actor),
                    (@linkB, @tenantB, @docB, 'attachment', 'procurement', @targetB, now(), @actor, now(), @actor);
                """;
            seed.Parameters.AddWithValue("docA", docA);
            seed.Parameters.AddWithValue("docB", docB);
            seed.Parameters.AddWithValue("revA", revA);
            seed.Parameters.AddWithValue("revB", revB);
            seed.Parameters.AddWithValue("linkA", linkA);
            seed.Parameters.AddWithValue("linkB", linkB);
            seed.Parameters.AddWithValue("tenantA", TenantA);
            seed.Parameters.AddWithValue("tenantB", TenantB);
            seed.Parameters.AddWithValue("projectA", Guid.NewGuid());
            seed.Parameters.AddWithValue("projectB", Guid.NewGuid());
            seed.Parameters.AddWithValue("fileA", Guid.NewGuid());
            seed.Parameters.AddWithValue("fileB", Guid.NewGuid());
            seed.Parameters.AddWithValue("targetA", Guid.NewGuid());
            seed.Parameters.AddWithValue("targetB", Guid.NewGuid());
            seed.Parameters.AddWithValue("today", today);
            seed.Parameters.AddWithValue("actor", actor);
            await seed.ExecuteNonQueryAsync();
        }

        await using (var appA = await fixture.OpenAppAsync(TenantA.ToString()))
        {
            await using var read = appA.CreateCommand();
            read.CommandText = """
                SELECT
                    (SELECT count(*) FROM docs.documents),
                    (SELECT count(*) FROM docs.document_revisions),
                    (SELECT count(*) FROM docs.document_links),
                    (SELECT count(*) FROM docs.documents WHERE id = @docB);
                """;
            read.Parameters.AddWithValue("docB", docB);
            await using var reader = await read.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1L, reader.GetInt64(0));
            Assert.Equal(1L, reader.GetInt64(1));
            Assert.Equal(1L, reader.GetInt64(2));
            Assert.Equal(0L, reader.GetInt64(3));
        }

        await using (var appB = await fixture.OpenAppAsync(TenantB.ToString()))
        {
            await using var read = appB.CreateCommand();
            read.CommandText = "SELECT count(*) FROM docs.documents WHERE id = @docB;";
            read.Parameters.AddWithValue("docB", docB);
            Assert.Equal(1L, (long)(await read.ExecuteScalarAsync())!);

            await using var update = appB.CreateCommand();
            update.CommandText = "UPDATE docs.documents SET title_ar = 'hacked' WHERE id = @docA;";
            update.Parameters.AddWithValue("docA", docA);
            Assert.Equal(0, await update.ExecuteNonQueryAsync());

            await using var insert = appB.CreateCommand();
            insert.CommandText = """
                INSERT INTO docs.documents
                    (id, tenant_id, project_id, document_type_code, title_ar, status, created_at, updated_at)
                VALUES
                    (@id, @tenantA, @project, 'drawing', 'cross', 'uploaded', now(), now());
                """;
            insert.Parameters.AddWithValue("id", Guid.NewGuid());
            insert.Parameters.AddWithValue("tenantA", TenantA);
            insert.Parameters.AddWithValue("project", Guid.NewGuid());
            var ex = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        await using var noTenant = await fixture.OpenAppAsync();
        await using var none = noTenant.CreateCommand();
        none.CommandText = "SELECT count(*) FROM docs.documents;";
        Assert.Equal(0L, (long)(await none.ExecuteScalarAsync())!);
    }
}
