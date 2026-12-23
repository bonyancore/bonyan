using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 02 §11: seeds global notification templates for Core background jobs
    /// (<c>COR_QUALIFICATION_EXPIRING</c>, <c>COR_DUPLICATE_SUGGESTIONS</c>,
    /// <c>COR_FX_STALE</c>, and <c>COR_FISCAL_YEAR_MISSING</c>) in Arabic and English.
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
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_FX_STALE', 'en', 'in_app', 1, 'active',
                     'Stale exchange rate',
                     'Exchange rate for {{currency}} has not been updated for {{days}} days.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_FX_STALE', 'ar', 'in_app', 1, 'active',
                     'سعر صرف متقادم',
                     'سعر صرف {{currency}} لم يُحدَّث منذ {{days}} يوماً.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_FISCAL_YEAR_MISSING', 'en', 'in_app', 1, 'active',
                     'Fiscal year missing',
                     'No fiscal year covers the upcoming period ({{year}}).',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_FISCAL_YEAR_MISSING', 'ar', 'in_app', 1, 'active',
                     'سنة مالية مفقودة',
                     'لا توجد سنة مالية تغطي الفترة القادمة ({{year}}).',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_ACTIVATED', 'en', 'in_app', 1, 'active',
                     'Project activated',
                     'Project "{{project}}" has been activated.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_ACTIVATED', 'ar', 'in_app', 1, 'active',
                     'تم تفعيل المشروع',
                     'تم تفعيل المشروع «{{project}}».',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_OVERRIDE', 'en', 'in_app', 1, 'active',
                     'Project activated with readiness override',
                     'Project "{{project}}" was activated with readiness overrides: {{checks}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_OVERRIDE', 'ar', 'in_app', 1, 'active',
                     'تفعيل مشروع مع تجاوز الجاهزية',
                     'تم تفعيل المشروع «{{project}}» مع تجاوز فحوصات الجاهزية: {{checks}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_ON_HOLD', 'en', 'in_app', 1, 'active',
                     'Project placed on hold',
                     'Project "{{project}}" was placed on hold: {{reason}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_ON_HOLD', 'ar', 'in_app', 1, 'active',
                     'إيقاف المشروع مؤقتاً',
                     'تم إيقاف المشروع «{{project}}» مؤقتاً: {{reason}}.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_RESUMED', 'en', 'in_app', 1, 'active',
                     'Project resumed',
                     'Project "{{project}}" has been resumed.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PROJECT_RESUMED', 'ar', 'in_app', 1, 'active',
                     'استئناف المشروع',
                     'تم استئناف العمل على المشروع «{{project}}».',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_PENDING_REVIEW', 'en', 'in_app', 1, 'active',
                     'Party pending review',
                     'Party "{{party}}" requires review and approval.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_PENDING_REVIEW', 'ar', 'in_app', 1, 'active',
                     'طرف بانتظار المراجعة',
                     'الطرف «{{party}}» بانتظار المراجعة والاعتماد.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_BLOCKED', 'en', 'in_app', 1, 'active',
                     'Party blocked',
                     'Party "{{party}}" has been blocked.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_BLOCKED', 'ar', 'in_app', 1, 'active',
                     'حظر طرف',
                     'تم حظر الطرف «{{party}}».',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_BLOCK_REQUESTED', 'en', 'in_app', 1, 'active',
                     'Party block requested',
                     'A block request has been submitted for party "{{party}}".',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_PARTY_BLOCK_REQUESTED', 'ar', 'in_app', 1, 'active',
                     'طلب حظر طرف',
                     'تم تقديم طلب لحظر الطرف «{{party}}».',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_BANK_VERIFY_REQUESTED', 'en', 'in_app', 1, 'active',
                     'Bank account verification requested',
                     'Bank account for party "{{party}}" awaits verification.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_BANK_VERIFY_REQUESTED', 'ar', 'in_app', 1, 'active',
                     'طلب توثيق حساب بنكي',
                     'الحساب البنكي للطرف «{{party}}» بانتظار التوثيق.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_BANK_REJECTED', 'en', 'in_app', 1, 'active',
                     'Bank account rejected',
                     'Bank account for party "{{party}}" was rejected.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_BANK_REJECTED', 'ar', 'in_app', 1, 'active',
                     'رفض حساب بنكي',
                     'تم رفض الحساب البنكي للطرف «{{party}}».',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_MATERIAL_PENDING_REVIEW', 'en', 'in_app', 1, 'active',
                     'Material pending review',
                     'Material "{{material}}" requires review and approval.',
                     'core', false),
                    (gen_random_uuid(), NULL, 'COR_MATERIAL_PENDING_REVIEW', 'ar', 'in_app', 1, 'active',
                     'مادة بانتظار المراجعة',
                     'المادة «{{material}}» بانتظار المراجعة والاعتماد.',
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
                  AND code IN (
                      'COR_QUALIFICATION_EXPIRING',
                      'COR_DUPLICATE_SUGGESTIONS',
                      'COR_FX_STALE',
                      'COR_FISCAL_YEAR_MISSING',
                      'COR_PROJECT_ACTIVATED',
                      'COR_PROJECT_OVERRIDE',
                      'COR_PROJECT_ON_HOLD',
                      'COR_PROJECT_RESUMED',
                      'COR_PARTY_PENDING_REVIEW',
                      'COR_PARTY_BLOCKED',
                      'COR_PARTY_BLOCK_REQUESTED',
                      'COR_BANK_VERIFY_REQUESTED',
                      'COR_BANK_REJECTED',
                      'COR_MATERIAL_PENDING_REVIEW')
                  AND version = 1;
                """);
        }
    }
}
