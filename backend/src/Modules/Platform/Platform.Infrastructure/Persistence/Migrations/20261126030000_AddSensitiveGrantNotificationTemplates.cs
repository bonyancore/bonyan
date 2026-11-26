using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 01 §6.2 (BR-PLT-16) &amp; §11 (PLT-107): seeds the four global mandatory security
    /// notification templates for <c>PLT.SECURITY.SENSITIVE_GRANT</c> (Arabic/English x in_app/email)
    /// using role-oriented placeholders (<c>{{permission}}</c>, <c>{{roleName}}</c>).
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261126030000_AddSensitiveGrantNotificationTemplates")]
    public partial class AddSensitiveGrantNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'PLT.SECURITY.SENSITIVE_GRANT', 'en', 'in_app', 1, 'active',
                     'Sensitive permission granted',
                     'Sensitive permission ({{permission}}) was granted to role {{roleName}}.',
                     'security', true),
                    (gen_random_uuid(), NULL, 'PLT.SECURITY.SENSITIVE_GRANT', 'ar', 'in_app', 1, 'active',
                     'تم منح صلاحية حساسة',
                     'تم منح الصلاحية الحساسة ({{permission}}) إلى الدور {{roleName}}.',
                     'security', true),
                    (gen_random_uuid(), NULL, 'PLT.SECURITY.SENSITIVE_GRANT', 'en', 'email', 1, 'active',
                     'Sensitive permission granted',
                     'Sensitive permission ({{permission}}) was granted to role {{roleName}}. Open the platform to review role permissions.',
                     'security', true),
                    (gen_random_uuid(), NULL, 'PLT.SECURITY.SENSITIVE_GRANT', 'ar', 'email', 1, 'active',
                     'تم منح صلاحية حساسة',
                     'تم منح الصلاحية الحساسة ({{permission}}) إلى الدور {{roleName}}. افتح المنصة لمراجعة صلاحيات الدور.',
                     'security', true)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL
                  AND code = 'PLT.SECURITY.SENSITIVE_GRANT'
                  AND version = 1;
                """);
        }
    }
}
