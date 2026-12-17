using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// Deterministically synchronises the 46 Procurement, Cash, and Docs module permissions declared on
/// <c>IModule.Permissions</c> into <c>platform.permissions</c> and grants Notion-aligned default
/// system-role memberships in <c>platform.role_permissions</c>.
/// All permission metadata and role-grant tuples are snapshotted as immutable migration constants
/// so future catalog edits never alter this historical migration's SQL.
/// Per Spec 01 §2 and Specs 06/10/12 §10, <c>tenant_admin</c> receives zero business-data grants.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261215120500_SyncProcurementCashDocsPermissions")]
public partial class SyncProcurementCashDocsPermissions : Migration
{
    private sealed record PermissionRow(
        string Code,
        string Module,
        string Resource,
        string Action,
        string NameAr,
        string NameEn,
        string Description,
        bool IsAmountLimited = false,
        bool IsProjectScoped = false,
        bool IsSensitive = false,
        string MinPlan = "starter",
        string Release = "R1");

    private sealed record RoleGrantRow(
        string RoleCode,
        string PermissionCode,
        string FieldScope = "all");

    private static readonly PermissionRow[] Permissions =
    [
        new("procurement.purchase_order.create", "procurement", "purchase_order", "create", "إنشاء أمر شراء", "Create Purchase Order", "Create, edit and submit purchase orders", IsProjectScoped: true),
        new("procurement.purchase_order.view", "procurement", "purchase_order", "view", "عرض أوامر الشراء", "View Purchase Orders", "View purchase orders", IsProjectScoped: true),
        new("procurement.purchase_order.issue", "procurement", "purchase_order", "issue", "إصدار أمر شراء", "Issue Purchase Order", "Issue approved purchase orders", IsProjectScoped: true),
        new("procurement.purchase_order.amend", "procurement", "purchase_order", "amend", "تعديل أمر شراء", "Amend Purchase Order", "Amend issued purchase orders", IsProjectScoped: true),
        new("procurement.purchase_order.cancel", "procurement", "purchase_order", "cancel", "إلغاء أمر شراء", "Cancel Purchase Order", "Cancel purchase orders", IsProjectScoped: true),
        new("procurement.rfq.create", "procurement", "rfq", "create", "إنشاء طلب عرض سعر", "Create RFQ", "Create RFQs from approved purchase requests", IsProjectScoped: true),
        new("procurement.rfq.view", "procurement", "rfq", "view", "عرض طلبات عروض الأسعار", "View RFQs", "View RFQs, quotes and comparisons", IsProjectScoped: true),
        new("procurement.rfq.invite", "procurement", "rfq", "invite", "دعوة موردين لطلب عرض سعر", "Invite Suppliers to RFQ", "Invite suppliers to RFQs", IsProjectScoped: true),
        new("procurement.rfq.quote.capture", "procurement", "rfq_quote", "capture", "تسجيل عرض سعر", "Capture RFQ Quote", "Capture and revise supplier quotes", IsProjectScoped: true),
        new("procurement.rfq.quote.capture_late", "procurement", "rfq_quote", "capture_late", "تسجيل عرض سعر متأخر", "Capture Late RFQ Quote", "Capture supplier quotes after the deadline", IsProjectScoped: true, IsSensitive: true),
        new("procurement.rfq.close", "procurement", "rfq", "close", "إغلاق طلب عرض سعر", "Close RFQ", "Close, extend or reopen RFQs", IsProjectScoped: true),
        new("procurement.rfq.award", "procurement", "rfq", "award", "ترسية طلب عرض سعر", "Award RFQ", "Freeze comparisons and award RFQs", IsProjectScoped: true),
        new("procurement.rfq.cancel", "procurement", "rfq", "cancel", "إلغاء طلب عرض سعر", "Cancel RFQ", "Cancel RFQs", IsProjectScoped: true),
        new("procurement.payment_batch.create", "procurement", "payment_batch", "create", "إنشاء دفعة سداد", "Create Payment Batch", "Create and submit payment batches", IsProjectScoped: true),
        new("procurement.payment_batch.view", "procurement", "payment_batch", "view", "عرض دفعات السداد", "View Payment Batches", "View payment batches", IsProjectScoped: true),
        new("procurement.payment_batch.release", "procurement", "payment_batch", "release", "إطلاق دفعة سداد", "Release Payment Batch", "Release an approved payment batch", IsProjectScoped: true, IsSensitive: true),
        new("procurement.payment_batch.execute", "procurement", "payment_batch", "execute", "تنفيذ دفعة سداد", "Execute Payment Batch", "Record payment execution and reversal", IsProjectScoped: true, IsSensitive: true),
        new("procurement.payment_batch.cancel", "procurement", "payment_batch", "cancel", "إلغاء دفعة سداد", "Cancel Payment Batch", "Cancel payment batches", IsProjectScoped: true),
        new("procurement.supplier.view", "procurement", "supplier", "view", "عرض الموردين", "View Suppliers", "View supplier profiles"),
        new("procurement.supplier.manage", "procurement", "supplier", "manage", "إدارة الموردين", "Manage Suppliers", "Manage supplier profiles"),
        new("procurement.supplier.override_status", "procurement", "supplier", "override_status", "تجاوز حالة المورد", "Override Supplier Status", "Override supplier status restrictions", IsSensitive: true),
        new("procurement.goods_receipt.create", "procurement", "goods_receipt", "create", "إنشاء إذن استلام", "Create Goods Receipt", "Create goods receipt drafts", IsProjectScoped: true),
        new("procurement.goods_receipt.view", "procurement", "goods_receipt", "view", "عرض أذون الاستلام", "View Goods Receipts", "View goods receipts", IsProjectScoped: true),
        new("procurement.goods_receipt.edit", "procurement", "goods_receipt", "edit", "تعديل إذن استلام", "Edit Goods Receipt", "Edit goods receipt drafts", IsProjectScoped: true),
        new("procurement.goods_receipt.post", "procurement", "goods_receipt", "post", "ترحيل إذن استلام", "Post Goods Receipt", "Post goods receipts", IsProjectScoped: true),
        new("procurement.goods_receipt.reverse", "procurement", "goods_receipt", "reverse", "عكس إذن استلام", "Reverse Goods Receipt", "Reverse posted goods receipts", IsProjectScoped: true, IsSensitive: true),
        new("procurement.goods_receipt.accept_over_tolerance", "procurement", "goods_receipt", "accept_over_tolerance", "قبول استلام فوق السماح", "Accept Over-Tolerance Delivery", "Accept deliveries over PO tolerance", IsProjectScoped: true, IsSensitive: true),
        new("procurement.supplier_invoice.create", "procurement", "supplier_invoice", "create", "تسجيل فاتورة مورد", "Create Supplier Invoice", "Register supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.view", "procurement", "supplier_invoice", "view", "عرض فواتير الموردين", "View Supplier Invoices", "View supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.match", "procurement", "supplier_invoice", "match", "مطابقة فاتورة مورد", "Match Supplier Invoice", "Match supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.dispute", "procurement", "supplier_invoice", "dispute", "اعتراض على فاتورة مورد", "Dispute Supplier Invoice", "Dispute supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.approve", "procurement", "supplier_invoice", "approve", "اعتماد فاتورة مورد", "Approve Supplier Invoice", "Submit invoices for approval", IsProjectScoped: true),
        new("procurement.supplier_invoice.post", "procurement", "supplier_invoice", "post", "ترحيل فاتورة مورد", "Post Supplier Invoice", "Post approved supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.hold", "procurement", "supplier_invoice", "hold", "تعليق فاتورة مورد", "Hold Supplier Invoice", "Hold or release supplier invoices", IsProjectScoped: true),
        new("procurement.supplier_invoice.reject", "procurement", "supplier_invoice", "reject", "رفض فاتورة مورد", "Reject Supplier Invoice", "Reject or cancel supplier invoices", IsProjectScoped: true),
        new("cash.receivable.view", "cash", "receivable", "view", "عرض المتحصلات النقدية", "View Cash Receivables", "View project cash receivables", IsProjectScoped: true),
        new("cash.receivable.create", "cash", "receivable", "create", "إنشاء متحصل نقدي", "Create Cash Receivable", "Create cash receivable entries", IsProjectScoped: true),
        new("cash.receivable.update", "cash", "receivable", "update", "تحديث متحصل نقدي", "Update Cash Receivable", "Update cash receivable status", IsProjectScoped: true),
        new("cash.payable.view", "cash", "payable", "view", "عرض المدفوعات النقدية", "View Cash Payables", "View project cash payables", IsProjectScoped: true),
        new("cash.payable.create", "cash", "payable", "create", "إنشاء مدفوع نقدي", "Create Cash Payable", "Create cash payable entries", IsProjectScoped: true),
        new("cash.payable.update", "cash", "payable", "update", "تحديث مدفوع نقدي", "Update Cash Payable", "Update cash payable status", IsProjectScoped: true),
        new("cash.forecast.view", "cash", "forecast", "view", "عرض التوقعات النقدية", "View Cash Forecast", "View 13-week cash flow forecast", IsProjectScoped: true),
        new("docs.document.create", "docs", "document", "create", "تسجيل مستند", "Create Document", "Register project documents", IsProjectScoped: true),
        new("docs.document.view", "docs", "document", "view", "عرض المستندات", "View Documents", "View project documents and revisions", IsProjectScoped: true),
        new("docs.document.update", "docs", "document", "update", "إضافة مراجعة مستند", "Update Document", "Add document revisions", IsProjectScoped: true),
        new("docs.document.record_decision", "docs", "document", "record_decision", "تسجيل قرار مراجعة مستند", "Record Document Decision", "Record document revision decisions", IsProjectScoped: true)
    ];

    private static readonly RoleGrantRow[] SystemRoleGrants =
    [
        // procurement.purchase_order.*
        new("procurement_officer", "procurement.purchase_order.create"),
        new("project_manager", "procurement.purchase_order.create"),
        new("owner_executive", "procurement.purchase_order.view"),
        new("procurement_officer", "procurement.purchase_order.view"),
        new("project_manager", "procurement.purchase_order.view"),
        new("finance_controller", "procurement.purchase_order.view"),
        new("cost_qs_engineer", "procurement.purchase_order.view"),
        new("owner_executive", "procurement.purchase_order.issue"),
        new("procurement_officer", "procurement.purchase_order.issue"),
        new("project_manager", "procurement.purchase_order.issue"),
        new("procurement_officer", "procurement.purchase_order.amend"),
        new("project_manager", "procurement.purchase_order.amend"),
        new("procurement_officer", "procurement.purchase_order.cancel"),
        new("project_manager", "procurement.purchase_order.cancel"),

        // procurement.rfq.*
        new("procurement_officer", "procurement.rfq.create"),
        new("owner_executive", "procurement.rfq.view"),
        new("procurement_officer", "procurement.rfq.view"),
        new("project_manager", "procurement.rfq.view"),
        new("finance_controller", "procurement.rfq.view"),
        new("superintendent", "procurement.rfq.view"),
        new("cost_qs_engineer", "procurement.rfq.view"),
        new("procurement_officer", "procurement.rfq.invite"),
        new("procurement_officer", "procurement.rfq.quote.capture"),
        new("procurement_officer", "procurement.rfq.quote.capture_late"),
        new("project_manager", "procurement.rfq.quote.capture_late"),
        new("procurement_officer", "procurement.rfq.close"),
        new("owner_executive", "procurement.rfq.award"),
        new("procurement_officer", "procurement.rfq.award"),
        new("project_manager", "procurement.rfq.award"),
        new("procurement_officer", "procurement.rfq.cancel"),

        // procurement.payment_batch.*
        new("finance_controller", "procurement.payment_batch.create"),
        new("owner_executive", "procurement.payment_batch.view"),
        new("finance_controller", "procurement.payment_batch.view"),
        new("project_manager", "procurement.payment_batch.view"),
        new("cost_qs_engineer", "procurement.payment_batch.view"),
        new("finance_controller", "procurement.payment_batch.release"),
        new("finance_controller", "procurement.payment_batch.execute"),
        new("finance_controller", "procurement.payment_batch.cancel"),

        // procurement.supplier.*
        new("owner_executive", "procurement.supplier.view"),
        new("procurement_officer", "procurement.supplier.view"),
        new("project_manager", "procurement.supplier.view"),
        new("finance_controller", "procurement.supplier.view"),
        new("superintendent", "procurement.supplier.view"),
        new("cost_qs_engineer", "procurement.supplier.view"),
        new("procurement_officer", "procurement.supplier.manage"),
        new("finance_controller", "procurement.supplier.manage"),
        new("owner_executive", "procurement.supplier.override_status"),
        new("project_manager", "procurement.supplier.override_status"),

        // procurement.goods_receipt.*
        new("superintendent", "procurement.goods_receipt.create"),
        new("foreman", "procurement.goods_receipt.create"),
        new("procurement_officer", "procurement.goods_receipt.view"),
        new("project_manager", "procurement.goods_receipt.view"),
        new("superintendent", "procurement.goods_receipt.view"),
        new("foreman", "procurement.goods_receipt.view"),
        new("finance_controller", "procurement.goods_receipt.view"),
        new("cost_qs_engineer", "procurement.goods_receipt.view"),
        new("superintendent", "procurement.goods_receipt.edit"),
        new("foreman", "procurement.goods_receipt.edit"),
        new("superintendent", "procurement.goods_receipt.post"),
        new("foreman", "procurement.goods_receipt.post"),
        new("procurement_officer", "procurement.goods_receipt.reverse"),
        new("project_manager", "procurement.goods_receipt.reverse"),
        new("procurement_officer", "procurement.goods_receipt.accept_over_tolerance"),
        new("superintendent", "procurement.goods_receipt.accept_over_tolerance"),

        // procurement.supplier_invoice.*
        new("finance_controller", "procurement.supplier_invoice.create"),
        new("procurement_officer", "procurement.supplier_invoice.create"),
        new("owner_executive", "procurement.supplier_invoice.view"),
        new("finance_controller", "procurement.supplier_invoice.view"),
        new("procurement_officer", "procurement.supplier_invoice.view"),
        new("project_manager", "procurement.supplier_invoice.view"),
        new("cost_qs_engineer", "procurement.supplier_invoice.view"),
        new("finance_controller", "procurement.supplier_invoice.match"),
        new("finance_controller", "procurement.supplier_invoice.dispute"),
        new("procurement_officer", "procurement.supplier_invoice.dispute"),
        new("owner_executive", "procurement.supplier_invoice.approve"),
        new("finance_controller", "procurement.supplier_invoice.approve"),
        new("finance_controller", "procurement.supplier_invoice.post"),
        new("finance_controller", "procurement.supplier_invoice.hold"),
        new("finance_controller", "procurement.supplier_invoice.reject"),

        // cash.* (cash.payable.create intentionally has zero default role grants)
        new("owner_executive", "cash.receivable.view"),
        new("finance_controller", "cash.receivable.view"),
        new("project_manager", "cash.receivable.view"),
        new("contracts_manager", "cash.receivable.view"),
        new("finance_controller", "cash.receivable.create"),
        new("finance_controller", "cash.receivable.update"),
        new("owner_executive", "cash.payable.view"),
        new("finance_controller", "cash.payable.view"),
        new("project_manager", "cash.payable.view"),
        new("finance_controller", "cash.payable.update"),
        new("owner_executive", "cash.forecast.view"),
        new("finance_controller", "cash.forecast.view"),
        new("project_manager", "cash.forecast.view"),
        new("contracts_manager", "cash.forecast.view"),

        // docs.* (docs.document.update withheld from qa_qc_engineer/superintendent/procurement_officer until Docs enforces FieldScope.Own)
        new("document_controller", "docs.document.create"),
        new("qa_qc_engineer", "docs.document.create"),
        new("superintendent", "docs.document.create"),
        new("foreman", "docs.document.create"),
        new("project_manager", "docs.document.create"),
        new("procurement_officer", "docs.document.create"),
        new("owner_executive", "docs.document.view"),
        new("document_controller", "docs.document.view"),
        new("project_manager", "docs.document.view"),
        new("superintendent", "docs.document.view"),
        new("cost_qs_engineer", "docs.document.view"),
        new("contracts_manager", "docs.document.view"),
        new("qa_qc_engineer", "docs.document.view"),
        new("safety_officer", "docs.document.view"),
        new("document_controller", "docs.document.update"),
        new("project_manager", "docs.document.update"),
        new("document_controller", "docs.document.record_decision"),
        new("project_manager", "docs.document.record_decision")
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(BuildPermissionSql());
        migrationBuilder.Sql(BuildSystemRoleGrantsSql());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var permissionCodes = string.Join(", ", Permissions.Select(p => $"'{Sql(p.Code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({permissionCodes});

            DELETE FROM platform.permissions WHERE code IN ({permissionCodes});
            """);
    }

    private static string BuildPermissionSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
        sb.AppendLine("VALUES");
        for (var index = 0; index < Permissions.Length; index++)
        {
            var permission = Permissions[index];
            var comma = index < Permissions.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    (gen_random_uuid(), '{Sql(permission.Code)}', '{Sql(permission.Module)}', '{Sql(permission.Resource)}', '{Sql(permission.Action)}', '{Sql(permission.NameAr)}', '{Sql(permission.NameEn)}', '{Sql(permission.Description)}', {Bool(permission.IsAmountLimited)}, {Bool(permission.IsProjectScoped)}, {Bool(permission.IsSensitive)}, '{Sql(permission.MinPlan)}', '{Sql(permission.Release)}', NULL, now()){comma}");
        }

        sb.AppendLine("ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, description = EXCLUDED.description, is_amount_limited = EXCLUDED.is_amount_limited, is_project_scoped = EXCLUDED.is_project_scoped, is_sensitive = EXCLUDED.is_sensitive, min_plan = EXCLUDED.min_plan, release = EXCLUDED.release;");
        return sb.ToString();
    }

    private static string BuildSystemRoleGrantsSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
        sb.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, v.field_scope, now()");
        sb.AppendLine("FROM (VALUES");
        for (var index = 0; index < SystemRoleGrants.Length; index++)
        {
            var grant = SystemRoleGrants[index];
            var comma = index < SystemRoleGrants.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    ('{Sql(grant.RoleCode)}', '{Sql(grant.PermissionCode)}', '{Sql(grant.FieldScope)}'){comma}");
        }

        sb.AppendLine(") AS v(role_code, permission_code, field_scope)");
        sb.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
        sb.AppendLine("JOIN platform.permissions p ON p.code = v.permission_code");
        sb.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO UPDATE SET field_scope = EXCLUDED.field_scope;");
        return sb.ToString();
    }

    private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
    private static string Bool(bool value) => value ? "true" : "false";
}
