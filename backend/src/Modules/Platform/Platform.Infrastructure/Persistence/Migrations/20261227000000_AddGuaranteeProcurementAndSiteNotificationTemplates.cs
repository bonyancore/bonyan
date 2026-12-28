using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Seeds the global templates for the Contracts guarantee job (<c>con.guarantee.expiring</c>,
    /// <c>con.guarantee.expired</c>), Procurement event notifications, and Planning site-request
    /// notifications. Every placeholder is supplied by its producer. Additive and reversible; no
    /// column changes.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261227000000_AddGuaranteeProcurementAndSiteNotificationTemplates")]
    public partial class AddGuaranteeProcurementAndSiteNotificationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'con.guarantee.expiring', 'en', 'in_app', 1, 'active',
                     'Guarantee expiring soon',
                     'Guarantee {{no}} expires in {{days}} day(s).',
                     'contracts', false),
                    (gen_random_uuid(), NULL, 'con.guarantee.expiring', 'ar', 'in_app', 1, 'active',
                     'ضمان على وشك الانتهاء',
                     'الضمان {{no}} ينتهي خلال {{days}} يوم.',
                     'contracts', false),
                    (gen_random_uuid(), NULL, 'con.guarantee.expired', 'en', 'in_app', 1, 'active',
                     'Guarantee expired',
                     'Guarantee {{no}} expired on {{expiryDate}}.',
                     'contracts', false),
                    (gen_random_uuid(), NULL, 'con.guarantee.expired', 'ar', 'in_app', 1, 'active',
                     'انتهاء صلاحية الضمان',
                     'انتهت صلاحية الضمان {{no}} بتاريخ {{expiryDate}}.',
                     'contracts', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_order.issued', 'en', 'in_app', 1, 'active',
                     'Purchase order issued',
                     'Purchase order {{number}} was issued for {{amount}} {{currency}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_order.issued', 'ar', 'in_app', 1, 'active',
                     'صدر أمر شراء',
                     'تم إصدار أمر الشراء {{number}} بمبلغ {{amount}} {{currency}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_order.changed', 'en', 'in_app', 1, 'active',
                     'Purchase order changed',
                     'Purchase order updated ({{kind}}, version {{version}}).',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_order.changed', 'ar', 'in_app', 1, 'active',
                     'تغيير أمر شراء',
                     'تم تحديث أمر الشراء ({{kind}}، الإصدار {{version}}).',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_request.approved', 'en', 'in_app', 1, 'active',
                     'Purchase request approved',
                     'Purchase request {{number}} was approved.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_request.approved', 'ar', 'in_app', 1, 'active',
                     'اعتماد طلب شراء',
                     'تمت الموافقة على طلب الشراء {{number}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_request.cancelled', 'en', 'in_app', 1, 'active',
                     'Purchase request cancelled',
                     'Purchase request {{number}} was cancelled.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.purchase_request.cancelled', 'ar', 'in_app', 1, 'active',
                     'إلغاء طلب شراء',
                     'تم إلغاء طلب الشراء {{number}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.supplier_invoice.disputed', 'en', 'in_app', 1, 'active',
                     'Supplier invoice disputed',
                     'Supplier invoice {{number}} was disputed: {{reason}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.supplier_invoice.disputed', 'ar', 'in_app', 1, 'active',
                     'الاعتراض على فاتورة مورد',
                     'تم الاعتراض على فاتورة المورد {{number}}: {{reason}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.supplier_invoice.posted', 'en', 'in_app', 1, 'active',
                     'Supplier invoice posted',
                     'Supplier invoice {{number}} was posted for {{amount}} {{currency}}. Due date: {{dueDate}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.supplier_invoice.posted', 'ar', 'in_app', 1, 'active',
                     'ترحيل فاتورة مورد',
                     'تم ترحيل فاتورة المورد {{number}} بمبلغ {{amount}} {{currency}}. تاريخ الاستحقاق: {{dueDate}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.payment_scheduled', 'en', 'in_app', 1, 'active',
                     'Payment scheduled',
                     'Payment {{paymentNumber}} was scheduled for {{date}} for {{amount}} {{currency}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.payment_scheduled', 'ar', 'in_app', 1, 'active',
                     'جدولة دفعة',
                     'تمت جدولة الدفعة {{paymentNumber}} بتاريخ {{date}} بمبلغ {{amount}} {{currency}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.goods_receipt.posted', 'en', 'in_app', 1, 'active',
                     'Goods receipt posted',
                     'Goods receipt {{number}} was posted on {{date}} with accepted amount {{amount}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'prc.goods_receipt.posted', 'ar', 'in_app', 1, 'active',
                     'ترحيل إذن استلام',
                     'تم ترحيل إذن الاستلام {{number}} بتاريخ {{date}} بمبلغ مقبول {{amount}}.',
                     'procurement', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.confirmed', 'en', 'in_app', 1, 'active',
                     'Site request confirmed',
                     'Site request {{number}} was confirmed (needed by {{date}}).',
                     'site', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.confirmed', 'ar', 'in_app', 1, 'active',
                     'اعتماد طلب موقع',
                     'تم اعتماد طلب الموقع {{number}} (مطلوب بحلول {{date}}).',
                     'site', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.completed', 'en', 'in_app', 1, 'active',
                     'Site request completed',
                     'Site request {{number}} was completed.',
                     'site', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.completed', 'ar', 'in_app', 1, 'active',
                     'اكتمال طلب موقع',
                     'تم إكمال طلب الموقع {{number}}.',
                     'site', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.cancelled', 'en', 'in_app', 1, 'active',
                     'Site request cancelled',
                     'Site request {{number}} was cancelled.',
                     'site', false),
                    (gen_random_uuid(), NULL, 'plan.site_request.cancelled', 'ar', 'in_app', 1, 'active',
                     'إلغاء طلب موقع',
                     'تم إلغاء طلب الموقع {{number}}.',
                     'site', false)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL
                  AND version = 1
                  AND code IN (
                      'con.guarantee.expiring',
                      'con.guarantee.expired',
                      'prc.purchase_order.issued',
                      'prc.purchase_order.changed',
                      'prc.purchase_request.approved',
                      'prc.purchase_request.cancelled',
                      'prc.supplier_invoice.disputed',
                      'prc.supplier_invoice.posted',
                      'prc.payment_scheduled',
                      'prc.goods_receipt.posted',
                      'plan.site_request.confirmed',
                      'plan.site_request.completed',
                      'plan.site_request.cancelled');
                """);
        }
    }
}
