using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// PLT-233: Adds a read-only SECURITY DEFINER lookup that returns only the owner
/// identifiers for any matching refresh token (active, expired, revoked, rotated,
/// or consumed). It does not lock the row and does not replace token validation.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261227000000_AddRefreshTokenOwnerLookup")]
public partial class AddRefreshTokenOwnerLookup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION platform.lookup_refresh_token_owner(p_token_hash text)
            RETURNS TABLE (
                tenant_id uuid,
                user_id uuid
            )
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = platform, pg_temp
            AS $$
                SELECT rt.tenant_id, rt.user_id
                FROM platform.refresh_tokens rt
                WHERE rt.token_hash = p_token_hash
                LIMIT 1;
            $$;

            REVOKE ALL ON FUNCTION platform.lookup_refresh_token_owner(text) FROM PUBLIC;

            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                    GRANT EXECUTE ON FUNCTION platform.lookup_refresh_token_owner(text) TO app;
                END IF;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION IF EXISTS platform.lookup_refresh_token_owner(text);");
    }
}
