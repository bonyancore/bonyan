using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-209 Phase 3 and 4: the templates the new handlers render. Every placeholder here is a
    /// parameter the handler always supplies, so a missing parameter can only be a code defect, not
    /// a missing locale. Additive and reversible; no column changes.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261213120000_AddApprovalCostAndCashNotificationTemplates")]
    public partial class AddApprovalCostAndCashNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'approval.approved', 'en', 'in_app', 1, 'active',
                     'Approval granted',
                     '{{recordType}} {{recordNumber}} was approved ({{amount}} {{currency}}).',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.approved', 'ar', 'in_app', 1, 'active',
                     'تمت الموافقة',
                     'تمت الموافقة على {{recordType}} {{recordNumber}} ({{amount}} {{currency}}).',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.rejected', 'en', 'in_app', 1, 'active',
                     'Approval rejected',
                     '{{recordType}} {{recordNumber}} was rejected ({{amount}} {{currency}}).',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'approval.rejected', 'ar', 'in_app', 1, 'active',
                     'تم رفض الموافقة',
                     'تم رفض {{recordType}} {{recordNumber}} ({{amount}} {{currency}}).',
                     'approval', true),
                    (gen_random_uuid(), NULL, 'cost.budget_approved', 'en', 'in_app', 1, 'active',
                     'Budget approved',
                     'Budget version {{version}} was approved ({{amount}} {{currency}}).',
                     'budget', false),
                    (gen_random_uuid(), NULL, 'cost.budget_approved', 'ar', 'in_app', 1, 'active',
                     'تم اعتماد الموازنة',
                     'تم اعتماد إصدار الموازنة {{version}} ({{amount}} {{currency}}).',
                     'budget', false),
                    (gen_random_uuid(), NULL, 'cost.budget_revised', 'en', 'in_app', 1, 'active',
                     'Budget revised',
                     'Budget version {{version}} replaced version {{previousVersion}} ({{amount}} {{currency}}).',
                     'budget', false),
                    (gen_random_uuid(), NULL, 'cost.budget_revised', 'ar', 'in_app', 1, 'active',
                     'تم تعديل الموازنة',
                     'الإصدار {{version}} حل محل الإصدار {{previousVersion}} ({{amount}} {{currency}}).',
                     'budget', false),
                    (gen_random_uuid(), NULL, 'cash.forecast_refreshed', 'en', 'in_app', 1, 'active',
                     'Cash forecast updated',
                     'The 13-week forecast starting {{startWeek}} was refreshed. Lowest balance: {{lowestBalance}}.',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.forecast_refreshed', 'ar', 'in_app', 1, 'active',
                     'تم تحديث توقع النقدية',
                     'تم تحديث توقع 13 أسبوعاً بدءاً من {{startWeek}}. أقل رصيد: {{lowestBalance}}.',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.shortfall_detected', 'en', 'in_app', 1, 'active',
                     'Cash shortfall detected',
                     'The forecast shows {{shortfallWeekCount}} week(s) below the floor from {{firstShortfallWeek}}. Lowest balance: {{lowestBalance}}.',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.shortfall_detected', 'ar', 'in_app', 1, 'active',
                     'تم رصد عجز نقدي',
                     'التوقع يظهر {{shortfallWeekCount}} أسبوعاً تحت الحد بدءاً من {{firstShortfallWeek}}. أقل رصيد: {{lowestBalance}}.',
                     'cashflow', false)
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
                    'approval.approved', 'approval.rejected',
                    'cost.budget_approved', 'cost.budget_revised',
                    'cash.forecast_refreshed', 'cash.shortfall_detected');
                """);
        }
    }
}
