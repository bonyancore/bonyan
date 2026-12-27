using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// CSH-208: seeds global AR/EN in-app notification templates for the scheduled Cash alerts
    /// (overdue receivables, due or overdue payables, and maturing or overdue cheques).
    /// Follows the existing Platform template-seeding pattern; runs before the Cash alert job.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261227160000_AddCashScheduledAlertNotificationTemplates")]
    public partial class AddCashScheduledAlertNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'cash.receivable_overdue', 'en', 'in_app', 1, 'active',
                     'Overdue receivable',
                     'Receivable {{reference}} ({{amount}} {{currency}}) was expected on {{dueDate}} and is {{daysOverdue}} day(s) overdue.',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.receivable_overdue', 'ar', 'in_app', 1, 'active',
                     'ذمة مدينة متأخرة',
                     'الذمة المدينة {{reference}} ({{amount}} {{currency}}) كان تاريخ تحصيلها المتوقع {{dueDate}} ومتأخرة {{daysOverdue}} يوم.',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.payable_due', 'en', 'in_app', 1, 'active',
                     'Payable due',
                     'Payable {{reference}} ({{amount}} {{currency}}) is due on {{dueDate}} ({{daysUntilDue}} day(s) from today, status: {{status}}).',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.payable_due', 'ar', 'in_app', 1, 'active',
                     'ذمة دائنة مستحقة',
                     'الذمة الدائنة {{reference}} ({{amount}} {{currency}}) مستحقة في {{dueDate}} ({{daysUntilDue}} يوم من اليوم، الحالة: {{status}}).',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.cheque_due', 'en', 'in_app', 1, 'active',
                     'Cheque maturity reminder',
                     'Cheque {{chequeNumber}} ({{direction}}) from {{counterparty}} for {{amount}} {{currency}} matures on {{dueDate}} ({{daysUntilDue}} day(s) from today).',
                     'cashflow', false),
                    (gen_random_uuid(), NULL, 'cash.cheque_due', 'ar', 'in_app', 1, 'active',
                     'تذكير باستحقاق شيك',
                     'الشيك {{chequeNumber}} ({{direction}}) من {{counterparty}} بمبلغ {{amount}} {{currency}} يستحق في {{dueDate}} ({{daysUntilDue}} يوم من اليوم).',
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
                  AND code IN ('cash.receivable_overdue', 'cash.payable_due', 'cash.cheque_due');
                """);
        }
    }
}
