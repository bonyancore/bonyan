using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 02 §11: seeds global notification templates for Core background jobs
    /// (<c>COR_QUALIFICATION_EXPIRING</c> and <c>COR_DUPLICATE_SUGGESTIONS</c>) in Arabic and English.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261217120000_AddCoreJobNotificationTemplates")]
    public partial class AddCoreJobNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'COR_QUALIFICATION_EXPIRING', 'en', 'in_app', 1, 'active',
                     'Party qualification expiring',
                     'Qualification for party "{{party}}" expires on {{date}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_QUALIFICATION_EXPIRING', 'ar', 'in_app', 1, 'active',
                     'انتهاء تأهيل طرف',
                     'تأهيل المورد «{{party}}» ينتهي في {{date}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_DUPLICATE_SUGGESTIONS', 'en', 'in_app', 1, 'active',
                     'Duplicate merge suggestions',
                     'There are {{count}} open duplicate party merge suggestions.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_DUPLICATE_SUGGESTIONS', 'ar', 'in_app', 1, 'active',
                     'اقتراحات دمج مكررة',
                     'يوجد {{count}} اقتراحات لدمج أطراف مكررة.',
                     'core', false)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL
                  AND code IN ('COR_QUALIFICATION_EXPIRING', 'COR_DUPLICATE_SUGGESTIONS')
                  AND version = 1;
                """);
        }
    }
}
