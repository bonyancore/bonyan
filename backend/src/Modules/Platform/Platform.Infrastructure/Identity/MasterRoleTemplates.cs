using Construction.Platform.Core.Domain.Identity;

namespace Construction.Platform.Infrastructure.Identity;

public sealed record RoleGrantTemplate(string PermissionCode, FieldScope FieldScope = FieldScope.All);

public sealed record SystemRoleTemplate(
    string Code,
    string NameAr,
    string NameEn,
    string Description,
    string Audience,
    bool IsAssignable,
    IReadOnlyList<RoleGrantTemplate> Grants);

/// <summary>
/// Authoritative 16 system-role templates and their Spec 01 §10.2 permission grant matrix.
/// </summary>
public static class MasterRoleTemplates
{
    private static readonly Dictionary<string, string[]> RolePermissionsMap = BuildRoleGrantMatrix();

    public static readonly IReadOnlyList<SystemRoleTemplate> All =
    [
        Create("tenant_admin", "مدير النظام", "Tenant Administrator", "Full platform management, user administration, security.", Role.AudienceInternal),
        Create("owner_executive", "المالك / المدير التنفيذي", "Owner / Executive", "Multi-project read-all, executive approval, audit review.", Role.AudienceInternal),
        Create("project_manager", "مدير المشروع", "Project Manager", "Project member management, approval authority, task coordination.", Role.AudienceInternal),
        Create("superintendent", "مهندس الموقع", "Site Superintendent", "Site writes, snag verification, photo uploads, mobile operations.", Role.AudienceInternal),
        Create("foreman", "مراقب الموقع", "Site Foreman", "Mobile progress logging, snag capture. Costs default-hidden.", Role.AudienceInternal),
        Create("procurement_officer", "مسؤول المشتريات", "Procurement Officer", "PO creation, vendor quotes, purchase requests, materials.", Role.AudienceInternal),
        Create("finance_controller", "المراقب المالي", "Finance Controller", "Payment approvals, bank account verification, tax codes.", Role.AudienceInternal),
        Create("cost_qs_engineer", "مهندس التكاليف وحصر الكميات", "Cost & QS Engineer", "BOQs, variations, budget lines, cost codes.", Role.AudienceInternal),
        Create("contracts_manager", "مدير العقود", "Contracts Manager", "Subcontracts, client agreements, payment applications.", Role.AudienceInternal),
        Create("document_controller", "مراقب الوثائق", "Document Controller", "File management, drawing revisions, transmittals.", Role.AudienceInternal),
        Create("qa_qc_engineer", "مهندس الجودة", "QA/QC Engineer", "Inspections, non-conformance reports.", Role.AudienceInternal),
        Create("safety_officer", "مسؤول السلامة", "Safety Officer", "Safety incidents, hazard logs, compliance checklists.", Role.AudienceInternal),
        Create("estimator", "مهندس التسعير", "Estimator", "Tender BOQ pricing, bid preparation, rate library management.", Role.AudienceInternal),
        Create("supplier_user", "مستخدم المورد", "Supplier User", "External supplier portal representative (aud=portal).", Role.AudienceExternal),
        Create("subcontractor_user", "مستخدم مقاول الباطن", "Subcontractor User", "External subcontractor portal representative (aud=portal).", Role.AudienceExternal),
        Create("client_user", "مستخدم العميل", "Client User", "External client / consultant portal representative (aud=portal).", Role.AudienceExternal)
    ];

    public static readonly IReadOnlySet<string> ReservedSystemRoleCodes = new HashSet<string>(
        All.Select(r => r.Code),
        StringComparer.OrdinalIgnoreCase);

    private static SystemRoleTemplate Create(
        string code,
        string nameAr,
        string nameEn,
        string description,
        string audience)
    {
        var grants = RolePermissionsMap.TryGetValue(code, out var permCodes)
            ? permCodes.Select(p => new RoleGrantTemplate(p, FieldScope.All)).ToArray()
            : Array.Empty<RoleGrantTemplate>();

        return new SystemRoleTemplate(
            code,
            nameAr,
            nameEn,
            description,
            audience,
            IsAssignable: true,
            Grants: grants);
    }

    private static Dictionary<string, string[]> BuildRoleGrantMatrix()
    {
        string[] all13Internal =
        [
            "tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman",
            "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager",
            "document_controller", "qa_qc_engineer", "safety_officer", "estimator"
        ];

        string[] all13ExceptForeman = all13Internal.Where(r => r != "foreman").ToArray();

        // Authoritative Spec 01 §10.2 grant matrix (Plan §6)
        (string PermissionCode, string[] Roles)[] matrix =
        [
            ("platform.tenant.manage", ["tenant_admin"]),
            ("platform.tenant.view_settings", ["tenant_admin", "owner_executive", "project_manager", "finance_controller"]),
            ("platform.tenant.delete", ["tenant_admin"]),
            ("platform.export.request", ["tenant_admin", "owner_executive"]),
            ("platform.export.approve", ["tenant_admin", "owner_executive"]),
            ("platform.user.view", ["tenant_admin", "owner_executive", "project_manager"]),
            ("platform.user.manage", ["tenant_admin"]),
            ("platform.role.view", ["tenant_admin", "owner_executive"]),
            ("platform.role.manage", ["tenant_admin"]),
            ("platform.project.view_all", ["tenant_admin", "owner_executive"]),
            ("platform.project_member.manage", ["tenant_admin", "project_manager"]),
            ("platform.visibility.manage", ["tenant_admin"]),
            ("platform.approval_policy.view", ["tenant_admin", "owner_executive", "project_manager", "finance_controller"]),
            ("platform.approval_policy.manage", ["tenant_admin"]),
            ("platform.approval_policy.manage_custom", ["tenant_admin"]),
            ("platform.approval.view_all", ["tenant_admin", "owner_executive"]),
            ("platform.approval.decide", ["project_manager", "finance_controller", "owner_executive", "cost_qs_engineer", "contracts_manager", "superintendent", "procurement_officer"]),
            ("platform.approval.cancel_any", ["tenant_admin", "owner_executive"]),
            ("platform.approval.reassign", ["tenant_admin"]),
            ("platform.approval.delegate", ["project_manager", "finance_controller", "owner_executive", "contracts_manager", "cost_qs_engineer", "procurement_officer"]),
            ("platform.approval.manage", ["tenant_admin"]),
            ("platform.outbox.view", ["tenant_admin"]),
            ("platform.outbox.manage", ["tenant_admin"]),
            ("platform.audit.view", ["tenant_admin", "owner_executive", "finance_controller"]),
            ("platform.audit.view_record", ["project_manager", "finance_controller", "contracts_manager", "cost_qs_engineer", "document_controller"]),
            ("platform.audit.verify", ["tenant_admin"]),
            ("platform.file.view", all13Internal),
            ("platform.file.upload", all13Internal),
            ("platform.file.manage", ["tenant_admin", "document_controller"]),
            ("platform.notification.manage_templates", ["tenant_admin"]),
            ("platform.task.view_all", ["tenant_admin", "project_manager"]),
            ("platform.task.create", all13ExceptForeman),
            ("platform.task.manage", ["tenant_admin", "project_manager"]),
            ("platform.comment.create", all13Internal),
            ("platform.comment.moderate", ["tenant_admin", "project_manager"]),
            ("platform.number_series.view", ["tenant_admin", "finance_controller"]),
            ("platform.number_series.manage", ["tenant_admin"]),
            ("platform.import.view", ["tenant_admin"]), // Interim approved grant per Plan §6
            ("platform.search.manage", ["tenant_admin"]),
            ("platform.job.view", ["tenant_admin"]),
            ("platform.job.run", ["tenant_admin"]),
            ("platform.job.manage", ["tenant_admin"]),
            ("platform.view.share", ["tenant_admin", "project_manager"]),
            ("platform.localization.view", ["tenant_admin"]),
            ("platform.localization.manage", ["tenant_admin"]),
            ("platform.plan.view", ["tenant_admin", "owner_executive"]),
            ("platform.entitlement.read", ["tenant_admin", "owner_executive"])
        ];

        var byRole = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (perm, roles) in matrix)
        {
            foreach (var role in roles)
            {
                if (!byRole.TryGetValue(role, out var list))
                {
                    list = [];
                    byRole[role] = list;
                }
                list.Add(perm);
            }
        }

        return byRole.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray(), StringComparer.Ordinal);
    }
}
