using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-209-B: the daily digest template and the three Platform event templates, in Arabic and
    /// English. Every placeholder is a parameter the handler always supplies. Additive and reversible;
    /// no column changes.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261213180000_AddDigestAndIdentityNotificationTemplates")]
    public partial class AddDigestAndIdentityNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'digest.daily', 'en', 'in_app', 1, 'active',
                     'Your daily summary',
                     'You have {{count}} unread notification(s) for {{date}}.',
                     'system', false),
                    (gen_random_uuid(), NULL, 'digest.daily', 'ar', 'in_app', 1, 'active',
                     'ملخصك اليومي',
                     'لديك {{count}} إشعاراً غير مقروء بتاريخ {{date}}.',
                     'system', false),
                    (gen_random_uuid(), NULL, 'platform.user_invited', 'en', 'in_app', 1, 'active',
                     'Welcome to the workspace',
                     'You were invited to join. Your roles: {{roles}}.',
                     'account', false),
                    (gen_random_uuid(), NULL, 'platform.user_invited', 'ar', 'in_app', 1, 'active',
                     'مرحباً بك في مساحة العمل',
                     'تمت دعوتك للانضمام. أدوارك: {{roles}}.',
                     'account', false),
                    (gen_random_uuid(), NULL, 'platform.tenant_plan_changed', 'en', 'in_app', 1, 'active',
                     'Subscription plan changed',
                     'The plan changed from {{previousPlan}} to {{newPlan}}.',
                     'account', true),
                    (gen_random_uuid(), NULL, 'platform.tenant_plan_changed', 'ar', 'in_app', 1, 'active',
                     'تم تغيير خطة الاشتراك',
                     'تغيرت الخطة من {{previousPlan}} إلى {{newPlan}}.',
                     'account', true),
                    (gen_random_uuid(), NULL, 'platform.entitlement_changed', 'en', 'in_app', 1, 'active',
                     'Module access changed',
                     'Module {{moduleCode}} changed from {{previousStatus}} to {{newStatus}}.',
                     'account', false),
                    (gen_random_uuid(), NULL, 'platform.entitlement_changed', 'ar', 'in_app', 1, 'active',
                     'تم تغيير صلاحية الوحدة',
                     'الوحدة {{moduleCode}} تغيرت من {{previousStatus}} إلى {{newStatus}}.',
                     'account', false)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL
                  AND code IN (
                    'digest.daily', 'platform.user_invited',
                    'platform.tenant_plan_changed', 'platform.entitlement_changed');
                """);
        }
    }
}
