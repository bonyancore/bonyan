namespace Construction.Platform.Infrastructure.Identity;

public sealed record PermissionCatalogSeed(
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

/// <summary>
/// Closed catalogue of the 46 authoritative platform permission codes (Spec 01 §10.2).
/// </summary>
public static class PlatformPermissions
{
    public static readonly IReadOnlyList<PermissionCatalogSeed> Catalog =
    [
        new("platform.tenant.manage", "platform", "tenant", "manage", "إدارة المستأجر", "Manage Tenant", "Manage tenant profile and settings"),
        new("platform.tenant.view_settings", "platform", "tenant", "view_settings", "عرض إعدادات المستأجر", "View Tenant Settings", "View tenant configuration settings"),
        new("platform.tenant.delete", "platform", "tenant", "delete", "حذف المستأجر", "Delete Tenant", "Soft delete tenant workspace", IsSensitive: true),
        new("platform.export.request", "platform", "export", "request", "طلب تصدير البيانات", "Request Data Export", "Request tenant data export", IsSensitive: true),
        new("platform.export.approve", "platform", "export", "approve", "اعتماد تصدير البيانات", "Approve Data Export", "Approve tenant data export (dual approval)", IsSensitive: true),
        new("platform.user.view", "platform", "user", "view", "عرض المستخدمين", "View Users", "View tenant users and profiles"),
        new("platform.user.manage", "platform", "user", "manage", "إدارة المستخدمين", "Manage Users", "Create, update, deactivate users and assign roles", IsSensitive: true),
        new("platform.role.view", "platform", "role", "view", "عرض الأدوار", "View Roles", "View roles, permissions, and limit catalogue"),
        new("platform.role.manage", "platform", "role", "manage", "إدارة الأدوار", "Manage Roles", "Create/edit custom roles and limits", IsSensitive: true, MinPlan: "growth"),
        new("platform.project.view_all", "platform", "project", "view_all", "عرض جميع المشاريع", "View All Projects", "Read all projects regardless of project membership"),
        new("platform.project_member.manage", "platform", "project_member", "manage", "إدارة أعضاء المشروع", "Manage Project Members", "Manage project members and assign project roles", IsProjectScoped: true),
        new("platform.visibility.manage", "platform", "visibility", "manage", "إدارة رؤية الحقول", "Manage Field Visibility", "Manage field visibility and cost-hiding policies", IsSensitive: true),
        new("platform.approval_policy.view", "platform", "approval_policy", "view", "عرض سياسات الاعتماد", "View Approval Policies", "View approval chains and policy configurations"),
        new("platform.approval_policy.manage", "platform", "approval_policy", "manage", "إدارة سياسات الاعتماد", "Manage Approval Policies", "Edit limits of system approval templates"),
        new("platform.approval_policy.manage_custom", "platform", "approval_policy", "manage_custom", "إدارة سياسات الاعتماد المخصصة", "Manage Custom Approval Policies", "Create/configure custom approval policies", MinPlan: "growth"),
        new("platform.approval.view_all", "platform", "approval", "view_all", "عرض جميع طلبات الاعتماد", "View All Approvals", "Administrative view of all approval instances across tenant"),
        new("platform.approval.decide", "platform", "approval", "decide", "اتخاذ قرار الاعتماد", "Decide Approval", "Approve, reject, or return an active approval step", IsAmountLimited: true, IsProjectScoped: true),
        new("platform.approval.cancel_any", "platform", "approval", "cancel_any", "إلغاء أي طلب اعتماد", "Cancel Any Approval", "Administrative cancellation of any pending approval instance"),
        new("platform.approval.reassign", "platform", "approval", "reassign", "إعادة تعيين المعتمد", "Reassign Approval", "Reassign a pending approval step to another approver"),
        new("platform.approval.delegate", "platform", "approval", "delegate", "تفويض صلاحية الاعتماد", "Delegate Approval", "Delegate own approval authority to another user"),
        new("platform.approval.manage", "platform", "approval", "manage", "إدارة تفويضات الاعتماد", "Manage Approval Delegations", "Revoke others' approval delegations"),
        new("platform.outbox.view", "platform", "outbox", "view", "عرض صندوق الرسائل الميتة", "View Outbox Dead Letters", "View dead-letter outbox messages and lag metrics"),
        new("platform.outbox.manage", "platform", "outbox", "manage", "إدارة صندوق الرسائل الميتة", "Manage Outbox Dead Letters", "Replay or discard non-financial dead-letter messages"),
        new("platform.audit.view", "platform", "audit", "view", "عرض سجل التدقيق", "View Audit Log", "View tenant-wide audit log summaries and exports", IsSensitive: true),
        new("platform.audit.view_record", "platform", "audit", "view_record", "عرض تدقيق السجل", "View Record Audit", "View audit history for specific accessible business records", IsProjectScoped: true),
        new("platform.audit.verify", "platform", "audit", "verify", "التحقق من سلسلة التدقيق", "Verify Audit Chain", "Verify cryptographic SHA-256 audit hash chain"),
        new("platform.file.view", "platform", "file", "view", "عرض الملفات", "View Files", "View file metadata and obtain short-lived download URLs"),
        new("platform.file.upload", "platform", "file", "upload", "رفع الملفات", "Upload Files", "Initialize upload sessions, complete uploads, and attach links"),
        new("platform.file.manage", "platform", "file", "manage", "إدارة الملفات", "Manage Files", "Delete others' uploaded files (subject to legal hold)"),
        new("platform.notification.manage_templates", "platform", "notification", "manage_templates", "إدارة قوالب الإشعارات", "Manage Notification Templates", "Manage tenant notification wording and template overrides", MinPlan: "growth"),
        new("platform.task.view_all", "platform", "task", "view_all", "عرض جميع المهام", "View All Tasks", "View all tasks within visible projects", IsProjectScoped: true),
        new("platform.task.create", "platform", "task", "create", "إنشاء مهمة", "Create Task", "Create manual tasks and snag assignments"),
        new("platform.task.manage", "platform", "task", "manage", "إدارة المهام", "Manage Tasks", "Edit, reassign, or cancel tasks within visible projects", IsProjectScoped: true),
        new("platform.comment.create", "platform", "comment", "create", "إضافة تعليق", "Create Comment", "Post comments and mentions on accessible records"),
        new("platform.comment.moderate", "platform", "comment", "moderate", "إدارة التعليقات", "Moderate Comments", "Edit or remove inappropriate comments", IsProjectScoped: true),
        new("platform.number_series.view", "platform", "number_series", "view", "عرض سلاسل الترقيم", "View Number Series", "View number series definitions and counter previews"),
        new("platform.number_series.manage", "platform", "number_series", "manage", "إدارة سلاسل الترقيم", "Manage Number Series", "Configure number series prefixes, formats, and initial counters", IsSensitive: true),
        new("platform.import.view", "platform", "import", "view", "عرض عمليات الاستيراد", "View Imports", "View import batch history and error logs"),
        new("platform.search.manage", "platform", "search", "manage", "إدارة فهرس البحث", "Manage Search", "Trigger search index re-indexing and view health metrics"),
        new("platform.job.view", "platform", "job", "view", "عرض المهام المجدولة", "View Jobs", "View scheduled job configurations, run status, and metrics"),
        new("platform.job.run", "platform", "job", "run", "تشغيل المهام المجدولة", "Run Jobs", "Trigger manual execution of registered background jobs"),
        new("platform.job.manage", "platform", "job", "manage", "إدارة المهام المجدولة", "Manage Jobs", "Pause, resume, or configure tenant job schedules"),
        new("platform.view.share", "platform", "view", "share", "مشاركة العروض المحفوظة", "Share Saved Views", "Share saved filter and grid views with other team members"),
        new("platform.localization.view", "platform", "localization", "view", "عرض إعدادات التوطين", "View Localization", "View calendar, numeral, and localization preferences"),
        new("platform.localization.manage", "platform", "localization", "manage", "إدارة إعدادات التوطين", "Manage Localization", "Manage tenant default calendar and numeral formats"),
        new("platform.plan.view", "platform", "plan", "view", "عرض الباقة والاشتراك", "View Subscription Plan", "View current subscription plan, quotas, and feature flags"),
        new("platform.entitlement.read", "platform", "entitlement", "read", "عرض اشتراكات الوحدات", "View Module Entitlements", "View tenant module entitlements, effective status, and plan limits")
    ];

    public static readonly IReadOnlySet<string> All = new HashSet<string>(
        Catalog.Select(c => c.Code),
        StringComparer.Ordinal);
}
