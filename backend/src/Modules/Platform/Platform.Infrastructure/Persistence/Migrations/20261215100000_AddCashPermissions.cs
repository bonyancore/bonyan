using Construction.Platform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201: keeps the original migration id <c>20261215100000_AddCashPermissions</c> in the
/// migration history, but only removes the legacy Cash write codes
/// (receivable.create/update, payable.create/update) and their role grants.
/// The Spec 10 §10 codes are seeded by <see cref="AddCashPermissions"/> and
/// <see cref="AlignCashSpecPermissions"/>; this migration seeds nothing, so it is idempotent
/// and safe in both the fresh-database and already-migrated cases.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261215100000_AddCashPermissions")]
public partial class AddCashPermissionsLegacyCleanup : Migration
{
    private static readonly string[] LegacyCashCodes =
    [
        "cash.receivable.create",
        "cash.receivable.update",
        "cash.payable.create",
        "cash.payable.update"
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var legacyCodes = string.Join(", ", LegacyCashCodes.Select(code => $"'{Sql(code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({legacyCodes});

            DELETE FROM platform.permissions WHERE code IN ({legacyCodes});
            """);
    }

    /// <summary>
    /// The removed legacy codes are not restored on rollback: the catalogue no longer declares
    /// them, so re-inserting them would contradict <see cref="ModulePermissionCatalog"/>.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }

    private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}
