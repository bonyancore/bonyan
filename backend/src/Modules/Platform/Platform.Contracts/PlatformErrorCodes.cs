namespace Construction.Platform.Contracts;

/// <summary>
/// Platform module error codes (Notion 01 §12) with bilingual (English and Arabic) messages.
/// Every code carries the <c>platform.</c> prefix.
/// </summary>
public static class PlatformErrorCodes
{
    // Outbox / dead letters (PLT-204)
    public const string DeadMessageNotFound = "platform.dead_message_not_found";
    public const string DeadLetterResolved = "platform.dead_letter_resolved";
    public const string InvalidPagination = "platform.invalid_pagination";
    public const string InvalidFilter = "platform.invalid_filter";
    public const string FinancialEventRequiresOperator = "platform.financial_event_requires_operator";

    // Idempotency / preconditions (PLT-205)
    public const string IdempotencyKeyRequired = "platform.idempotency_key_required";
    public const string IdempotencyKeyInvalid = "platform.idempotency_key_invalid";
    public const string IdempotencyKeyReuse = "platform.idempotency_key_reuse";
    public const string RequestInProgress = "platform.request_in_progress";
    public const string IdempotencyReplayTooLarge = "platform.idempotency_replay_too_large";
    public const string PreconditionRequired = "platform.precondition_required";
    public const string PreconditionFailed = "platform.precondition_failed";
    public const string RequestTooLarge = "platform.request_too_large";

    // Number series (PLT-206)
    public const string NumberSeriesNotFound = "platform.number_series_not_found";
    public const string SeriesLocked = "platform.series_locked";
    public const string SeriesStartConflict = "platform.series_start_conflict";
    public const string NumberProjectRequired = "platform.number_project_required";
    public const string NumberCollision = "platform.number_collision";
    public const string NumberBusy = "platform.number_busy";
    public const string NumberFormatInvalid = "platform.number_format_invalid";

    // Imports (PLT-210, spec 01 §12)
    public const string ImportTypeUnknown = "platform.import_type_unknown";
    public const string ImportTooManyRows = "platform.import_too_many_rows";
    public const string ImportHasErrors = "platform.import_has_errors";
    public const string ImportInvalidState = "platform.import_invalid_state";
    public const string ImportBatchLimit = "platform.import_batch_limit";
    public const string ImportVerificationRequired = "platform.import_verification_required";
    public const string ImportNotFound = "platform.import_not_found";
    public const string ImportMappingIncomplete = "platform.import_mapping_incomplete";
    public const string FileStorageUnavailable = "platform.file_storage_unavailable";
    public const string FileStateInvalid = "platform.file_state_invalid";

    // Files (PLT-207)
    public const string FileNotFound = "platform.file_not_found";
    public const string FileTooLarge = "platform.file_too_large";
    public const string FileTypeNotAllowed = "platform.file_type_not_allowed";
    public const string FileSizeMismatch = "platform.file_size_mismatch";
    public const string FileQuarantined = "platform.file_quarantined";
    public const string FileNotAvailable = "platform.file_not_available";
    public const string FileAccessDenied = "platform.file_access_denied";
    public const string FileInUse = "platform.file_in_use";
    public const string FileLegalHold = "platform.file_legal_hold";
    public const string UploadExpired = "platform.upload_expired";
    public const string UploadIncomplete = "platform.upload_incomplete";
    public const string FileScanUnavailable = "platform.file_scan_unavailable";

    // Approvals (PLT-208)
    public const string ApprovalNoPolicy = "platform.approval_no_policy";
    public const string ApprovalPolicyOverlap = "platform.approval_policy_overlap";
    public const string ApprovalNotFound = "platform.approval_not_found";
    public const string ApprovalAlreadyDecided = "platform.approval_already_decided";
    public const string ApprovalSelfApprovalDenied = "platform.approval_self_approval_denied";
    public const string ApprovalNotApprover = "platform.approval_not_approver";
    public const string ApprovalReasonRequired = "platform.approval_reason_required";
    public const string ApprovalInvalidState = "platform.approval_invalid_state";

    // Notifications (PLT-209)
    public const string NotificationNotFound = "platform.notification_not_found";
    public const string NotificationPreferenceInvalid = "platform.notification_preference_invalid";
    public const string NotificationTemplateNotFound = "platform.notification_template_not_found";
    public const string NotificationTemplateInvalid = "platform.notification_template_invalid";
    public const string NotificationLinkInvalid = "platform.notification_link_invalid";
    public const string NotificationParamInvalid = "platform.notification_param_invalid";

    // Platform Tasks & Comments (PLT-220)
    public const string TaskNotFound = "platform.task_not_found";
    public const string TaskInvalidTransition = "platform.task_invalid_transition";
    public const string TaskForbidden = "platform.task_forbidden";
    public const string TaskAssigneeInvalid = "platform.task_assignee_invalid";
    public const string TaskProjectInvalid = "platform.task_project_invalid";
    public const string TaskSnoozeInvalid = "platform.task_snooze_invalid";
    public const string TaskSourceInvalid = "platform.task_source_invalid";
    public const string TaskValidationFailed = "platform.task_validation_failed";
    public const string TaskInvalidFilter = "platform.task_invalid_filter";
    public const string CommentNotFound = "platform.comment_not_found";
    public const string CommentInvalid = "platform.comment_invalid";
    public const string CommentForbidden = "platform.comment_forbidden";
    public const string CommentEditWindowClosed = "platform.comment_edit_window_closed";

    // Generic Platform Errors (Spec 01 §12)
    public const string NotFound = "platform.not_found";

    // RBAC — Roles & Permissions (PLT-107, Spec 01 §12)
    public const string RoleNotFound = NotFound;
    public const string RoleSystemImmutable = "platform.role_system_immutable";
    public const string RoleInUse = "platform.role_in_use";
    public const string RoleCodeTaken = "platform.role_code_taken";
    public const string LastTenantAdmin = "platform.last_tenant_admin";
    public const string PermissionPlanBlocked = "platform.permission_plan_blocked";
    public const string SensitiveReasonRequired = "platform.sensitive_reason_required";
    public const string SystemRoleMissing = "platform.system_role_missing";
    public const string ValidationFailed = "platform.validation_failed";

    // Project Membership (PLT-108, Spec 01 §7.3, §12)
    public const string MemberExists = "platform.member_exists";
    public const string Forbidden = "platform.forbidden";

    // Module Catalogue & Entitlements (PLT-110, Spec 17 §12)
    public const string ModuleNotEnabled = "platform.module_not_enabled";
    public const string ModuleReadOnly = "platform.module_read_only";
    public const string DependencyMissing = "platform.dependency_missing";
    public const string FoundationModuleImmutable = "platform.foundation_module_immutable";
    public const string LimitReached = "platform.limit_reached";

    // Operator APIs & Plan Catalogue (PLT-111, Spec 01 §12, Spec 17 §12)
    public const string TenantCodeTaken = "platform.tenant_code_taken";
    public const string TenantNameRequired = "platform.tenant_name_required";
    public const string TenantProvisioning = "platform.tenant_provisioning";
    public const string TenantProvisioningInvalidState = "platform.tenant_provisioning_invalid_state";
    public const string UserEmailTaken = "platform.user_email_taken";
    public const string PlanNotFound = "platform.plan_not_found";
    public const string PlanCodeTaken = "platform.plan_code_taken";
    public const string PlanUnavailable = "platform.plan_unavailable";
    public const string PlanInUse = "platform.plan_in_use";
    public const string DowngradeExceedsUsage = "platform.downgrade_exceeds_usage";
    public const string DowngradeReviewNotFound = "platform.downgrade_review_not_found";
    public const string DowngradeReviewInvalidState = "platform.downgrade_review_invalid_state";
    public const string UsageVerificationUnavailable = "platform.usage_verification_unavailable";
    public const string OperatorInvalidCredentials = "platform.operator_invalid_credentials";
    public const string OperatorMfaRequired = "platform.operator_mfa_required";
    public const string OperatorMfaNotEnrolled = "platform.operator_mfa_not_enrolled";
    public const string OperatorMfaInvalidCode = "platform.operator_mfa_invalid_code";
    public const string OperatorMfaAlreadyEnrolled = "platform.operator_mfa_already_enrolled";
    public const string TokenInvalid = "platform.token_invalid";
    public const string EmailDeliveryFailed = "platform.email_delivery_failed";

    // Identity & Password Policy (PLT-106, Spec 01 §6.1 BR-PLT-06)
    public const string PasswordPolicy = "platform.password_policy";

    // Global Search & Saved Views (PLT-217 / PLT-223, PLT-226/227)
    public const string SearchQueryInvalid = "platform.search_query_invalid";
    public const string SearchLimitInvalid = "platform.search_limit_invalid";
    public const string SavedViewNotFound = "platform.saved_view_not_found";
    public const string SavedViewForbidden = "platform.saved_view_forbidden";
    public const string SavedViewValidationFailed = "platform.saved_view_validation_failed";
    public const string SavedViewPayloadInvalid = "platform.saved_view_payload_invalid";
    public const string SavedViewNameTaken = "platform.saved_view_name_taken";

    public static readonly IReadOnlyDictionary<string, (string En, string Ar)> Messages =
        new Dictionary<string, (string En, string Ar)>
        {
            [DeadMessageNotFound] = (
                "The requested dead-letter message was not found.",
                "رسالة صندوق الرسائل الميتة المطلوبة غير موجودة."),
            [DeadLetterResolved] = (
                "The dead-letter message has already been resolved.",
                "تمت معالجة رسالة صندوق الرسائل الميتة مسبقاً."),
            [InvalidPagination] = (
                "Invalid pagination parameters provided.",
                "معلمات الترقيم غير صحيحة."),
            [InvalidFilter] = (
                "Invalid filter parameters provided.",
                "معلمات التصفية غير صحيحة."),
            [FinancialEventRequiresOperator] = (
                "Financial dead letters can only be replayed or discarded by a platform operator.",
                "لا يمكن إعادة أو إسقاط الرسائل المالية الميتة إلا بواسطة مشغل المنصة."),

            [IdempotencyKeyRequired] = (
                "An Idempotency-Key header is required for this request.",
                "رأس Idempotency-Key مطلوب لهذا الطلب."),
            [IdempotencyKeyInvalid] = (
                "The Idempotency-Key header is invalid.",
                "رأس Idempotency-Key غير صالح."),
            [IdempotencyKeyReuse] = (
                "The Idempotency-Key was already used with a different request.",
                "تم استخدام Idempotency-Key مسبقاً مع طلب مختلف."),
            [RequestInProgress] = (
                "An identical request is still in progress; retry shortly.",
                "هناك طلب مطابق قيد التنفيذ؛ أعد المحاولة بعد قليل."),
            [IdempotencyReplayTooLarge] = (
                "The stored response is too large to replay; follow the Location header.",
                "الاستجابة المخزنة أكبر من أن يعاد تشغيلها؛ اتبع رأس Location."),
            [PreconditionRequired] = (
                "An If-Match header is required for this operation.",
                "رأس If-Match مطلوب لهذه العملية."),
            [PreconditionFailed] = (
                "The resource version does not match the supplied If-Match header.",
                "إصدار المورد لا يطابق رأس If-Match المقدم."),
            [RequestTooLarge] = (
                "The request body is too large.",
                "جسم الطلب أكبر من المسموح."),

            [NumberSeriesNotFound] = (
                "The number series was not found.",
                "سلسلة الترقيم غير موجودة."),
            [SeriesLocked] = (
                "The number series is locked and can no longer be changed.",
                "سلسلة الترقيم مقفلة ولم يعد من الممكن تغييرها."),
            [SeriesStartConflict] = (
                "The new start value conflicts with numbers already issued.",
                "قيمة البداية الجديدة تتعارض مع أرقام صادرة مسبقاً."),
            [NumberProjectRequired] = (
                "A project is required by this number series.",
                "هذه السلسلة تتطلب مشروعاً."),
            [NumberCollision] = (
                "A duplicate document number was detected.",
                "تم اكتشاف تكرار في رقم المستند."),
            [NumberBusy] = (
                "The number series is busy; retry the operation.",
                "سلسلة الترقيم مشغولة؛ أعد المحاولة."),
            [NumberFormatInvalid] = (
                "The number format is invalid.",
                "صيغة الترقيم غير صالحة."),

            [FileNotFound] = (
                "The file was not found.",
                "الملف غير موجود."),
            [FileTooLarge] = (
                "The file exceeds the allowed size.",
                "الملف يتجاوز الحجم المسموح."),
            [FileTypeNotAllowed] = (
                "The file type is not allowed.",
                "نوع الملف غير مسموح."),
            [FileSizeMismatch] = (
                "The uploaded size does not match the declared size.",
                "حجم الملف المرفوع لا يطابق الحجم المعلن."),
            [FileQuarantined] = (
                "The file is quarantined and cannot be used.",
                "الملف محجوز ولا يمكن استخدامه."),
            [FileNotAvailable] = (
                "The file is not available for download.",
                "الملف غير متاح للتنزيل."),
            [FileAccessDenied] = (
                "Access to this file is denied.",
                "الوصول إلى هذا الملف مرفوض."),
            [FileInUse] = (
                "The file is linked to a posted financial record and cannot be deleted.",
                "الملف مرتبط بمستند مالي مرحل ولا يمكن حذفه."),
            [FileLegalHold] = (
                "The file is under legal hold.",
                "الملف خاضع لحجز قانوني."),
            [UploadExpired] = (
                "The upload session has expired.",
                "انتهت صلاحية جلسة الرفع."),
            [UploadIncomplete] = (
                "The upload has not been received by storage.",
                "لم يتم استلام الملف في التخزين."),
            [FileScanUnavailable] = (
                "The content scanner is unavailable; the file remains quarantined.",
                "فاحص المحتوى غير متاح؛ يبقى الملف محجوزاً."),

            [ApprovalNoPolicy] = (
                "No approval policy matches this request.",
                "لا توجد سياسة موافقة مطابقة لهذا الطلب."),
            [ApprovalPolicyOverlap] = (
                "The approval policy overlaps another policy with the same specificity and priority.",
                "سياسة الموافقة تتعارض مع سياسة أخرى بنفس التخصيص والأولوية."),
            [ApprovalNotFound] = (
                "The approval instance was not found.",
                "طلب الموافقة غير موجود."),
            [ApprovalAlreadyDecided] = (
                "The approval step has already been decided.",
                "تم اتخاذ قرار بشأن خطوة الموافقة مسبقاً."),
            [ApprovalSelfApprovalDenied] = (
                "A requester cannot approve their own request.",
                "لا يمكن لمقدم الطلب الموافقة على طلبه."),
            [ApprovalNotApprover] = (
                "The current user is not an approver for this step.",
                "المستخدم الحالي ليس من المعتمدين لهذه الخطوة."),
            [ApprovalReasonRequired] = (
                "A rejection reason is required.",
                "سبب الرفض مطلوب."),
            [ApprovalInvalidState] = (
                "The approval is not in a state that allows this action.",
                "الموافقة ليست في حالة تسمح بهذا الإجراء."),

            [NotificationNotFound] = (
                "The notification was not found.",
                "الإشعار غير موجود."),
            [NotificationPreferenceInvalid] = (
                "The notification preference is invalid.",
                "تفضيلات الإشعارات غير صالحة."),
            [NotificationTemplateNotFound] = (
                "The notification template was not found.",
                "قالب الإشعار غير موجود."),
            [NotificationTemplateInvalid] = (
                "The notification template is invalid.",
                "قالب الإشعار غير صالح."),
            [NotificationLinkInvalid] = (
                "The notification link is not allowed.",
                "رابط الإشعار غير مسموح."),
            [NotificationParamInvalid] = (
                "The notification parameters are invalid.",
                "معلمات الإشعار غير صالحة."),

            [TaskNotFound] = (
                "The task was not found.",
                "المهمة غير موجودة."),
            [TaskInvalidTransition] = (
                "The task status does not allow this action.",
                "حالة المهمة لا تسمح بهذا الإجراء."),
            [TaskForbidden] = (
                "You do not have permission to perform this action on this task.",
                "ليس لديك صلاحية لتنفيذ هذا الإجراء على هذه المهمة."),
            [TaskAssigneeInvalid] = (
                "The assignee is not an active member of this project.",
                "المسؤول ليس عضواً نشطاً في هذا المشروع."),
            [TaskProjectInvalid] = (
                "The selected project is not accessible.",
                "المشروع المحدد غير متاح."),
            [TaskSnoozeInvalid] = (
                "A future snoozedUntil time is required to snooze a task.",
                "مطلوب وقت تأجيل مستقبلي لتأجيل المهمة."),
            [TaskSourceInvalid] = (
                "The source record reference is invalid.",
                "مرجع السجل المصدر غير صالح."),
            [TaskValidationFailed] = (
                "Some task fields are invalid.",
                "بعض حقول المهمة غير صالحة."),
            [TaskInvalidFilter] = (
                "The task filter is invalid.",
                "معلمات تصفية المهام غير صالحة."),
            [CommentNotFound] = (
                "The comment was not found.",
                "التعليق غير موجود."),
            [CommentInvalid] = (
                "The comment is invalid.",
                "التعليق غير صالح."),
            [CommentForbidden] = (
                "Only the comment author or a comment moderator can perform this action.",
                "يمكن لكاتب التعليق أو مشرف التعليقات فقط تنفيذ هذا الإجراء."),
            [CommentEditWindowClosed] = (
                "The comment edit window has closed.",
                "انتهت مدة تعديل التعليق."),

            [NotFound] = (
                "The requested resource was not found.",
                "غير موجود."),
            [RoleSystemImmutable] = (
                "System role cannot be changed.",
                "الدور النظامي لا يمكن تعديله."),
            [RoleInUse] = (
                "Role is in use.",
                "الدور مستخدم."),
            [RoleCodeTaken] = (
                "Role code is already in use.",
                "رمز الدور مستخدم مسبقاً."),
            [LastTenantAdmin] = (
                "Cannot remove the last administrator.",
                "لا يمكن إزالة آخر مدير للنظام."),
            [PermissionPlanBlocked] = (
                "Permission not available in plan.",
                "الصلاحية غير متاحة في الباقة."),
            [SensitiveReasonRequired] = (
                "A reason is required.",
                "السبب مطلوب."),
            [SystemRoleMissing] = (
                "Required system role is missing for this tenant.",
                "الدور النظامي المطلوب مفقود لهذا المستأجر."),
            [ValidationFailed] = (
                "Validation failed.",
                "بيانات غير صحيحة."),
            [ImportTypeUnknown] = (
                "Unknown import type.",
                "نوع الاستيراد غير معروف."),
            [ImportTooManyRows] = (
                "Too many rows.",
                "عدد الصفوف يتجاوز الحد."),
            [ImportHasErrors] = (
                "Errors block the import.",
                "يوجد أخطاء تمنع الاستيراد."),
            [ImportInvalidState] = (
                "The batch state does not allow this action.",
                "حالة الدفعة لا تسمح بهذا الإجراء."),
            [ImportBatchLimit] = (
                "Too many open import batches.",
                "عدد دفعات الاستيراد المفتوحة تجاوز الحد."),
            [ImportVerificationRequired] = (
                "A second user must verify this import before it is committed.",
                "يجب أن يتحقق مستخدم آخر من الاستيراد قبل تنفيذه."),
            [ImportNotFound] = (
                "The import batch was not found.",
                "دفعة الاستيراد غير موجودة."),
            [ImportMappingIncomplete] = (
                "A required column is not mapped.",
                "يوجد عمود مطلوب غير مربوط."),
            [FileStorageUnavailable] = (
                "Object storage is not available.",
                "خدمة تخزين الملفات غير متاحة."),
            [FileStateInvalid] = (
                "The file cannot accept content in its current state.",
                "حالة الملف لا تسمح بهذا الإجراء."),
            [MemberExists] = (
                "The user is already a member of this project.",
                "المستخدم عضو بالفعل في هذا المشروع."),
            [Forbidden] = (
                "You do not have permission to perform this action on this project.",
                "ليس لديك صلاحية لتنفيذ هذا الإجراء على هذا المشروع."),
            [ModuleNotEnabled] = (
                "The company has no active entitlement for this module or feature.",
                "لا تملك الشركة اشتراكاً فعالاً لهذه الوحدة أو الميزة."),
            [ModuleReadOnly] = (
                "The module is read-only; creating, editing, and approving are blocked.",
                "الوحدة في وضع القراءة فقط؛ الإنشاء والتعديل والاعتماد غير مسموح بها."),
            [DependencyMissing] = (
                "A required module dependency is not enabled.",
                "توجد وحدة أساسية مطلوبة غير مفعلة."),
            [FoundationModuleImmutable] = (
                "Foundation modules cannot be disabled, downgraded, or removed.",
                "لا يمكن تعطيل أو تخفيض أو إزالة الوحدات الأساسية."),
            [LimitReached] = (
                "The subscription plan limit for this metric has been reached.",
                "تم الوصول إلى الحد الأقصى المسموح به لهذا المعيار في الباقة."),
            [TenantCodeTaken] = (
                "The requested tenant code is already in use.",
                "رمز الشركة المطلوب مستخدم بالفعل."),
            [TenantNameRequired] = (
                "At least one tenant name (Arabic or English) is required.",
                "يجب إدخال اسم واحد على الأقل للشركة (بالعربية أو الإنجليزية)."),
            [TenantProvisioning] = (
                "Tenant provisioning is not complete yet.",
                "لم يكتمل تهيئة مساحة عمل الشركة بعد."),
            [TenantProvisioningInvalidState] = (
                "The tenant is not in a provisioning state that can be retried.",
                "حالة الشركة لا تسمح بإعادة محاولة التهيئة."),
            [UserEmailTaken] = (
                "A user with this email address already exists.",
                "يوجد مستخدم مسجل بهذا البريد الإلكتروني بالفعل."),
            [PlanNotFound] = (
                "The requested subscription plan was not found.",
                "باقة الاشتراك المطلوبة غير موجودة."),
            [PlanCodeTaken] = (
                "A subscription plan with this code already exists.",
                "توجد باقة اشتراك بهذا الرمز بالفعل."),
            [PlanUnavailable] = (
                "The selected subscription plan is not available for new subscriptions.",
                "باقة الاشتراك المحددة غير متاحة للاشتراكات الجديدة."),
            [PlanInUse] = (
                "The subscription plan cannot be deleted because it is referenced by existing tenants.",
                "لا يمكن حذف باقة الاشتراك لأنها مستخدمة من قِبل شركات حالية."),
            [DowngradeExceedsUsage] = (
                "The tenant's current usage exceeds the target plan limits.",
                "الاستخدام الحالي للشركة يتجاوز حدود الباقة المستهدفة."),
            [DowngradeReviewNotFound] = (
                "The requested plan downgrade review was not found.",
                "طلب مراجعة تخفيض الباقة غير موجود."),
            [DowngradeReviewInvalidState] = (
                "The plan downgrade review cannot be confirmed in its current state.",
                "حالة طلب مراجعة تخفيض الباقة لا تسمح بتأكيده."),
            [UsageVerificationUnavailable] = (
                "Usage verification is unavailable; the plan downgrade cannot be applied safely.",
                "التحقق من الاستخدام غير متاح حالياً؛ لا يمكن تطبيق تخفيض الباقة."),
            [OperatorInvalidCredentials] = (
                "Invalid operator email or password.",
                "البريد الإلكتروني أو كلمة المرور للمشغل غير صحيحة."),
            [OperatorMfaRequired] = (
                "Operator multi-factor authentication is required.",
                "المصادقة متعددة العوامل للمشغل مطلوبة."),
            [OperatorMfaNotEnrolled] = (
                "Operator MFA is not enrolled yet; enroll and activate TOTP before logging in.",
                "لم يتم تفعيل المصادقة متعددة العوامل للمشغل بعد؛ يرجى التسجيل والتفعيل أولاً."),
            [OperatorMfaInvalidCode] = (
                "The submitted TOTP verification code is invalid or already used.",
                "رمز التحقق المقدم غير صحيح أو مستخدم مسبقاً."),
            [OperatorMfaAlreadyEnrolled] = (
                "Operator MFA is already enrolled and active.",
                "المصادقة متعددة العوامل للمشغل مفعلة بالفعل."),
            [TokenInvalid] = (
                "The invitation token is invalid, expired, or has already been used.",
                "رمز الدعوة غير صالح أو منتهي الصلاحية أو تم استخدامه مسبقاً."),
            [EmailDeliveryFailed] = (
                "Invitation email delivery failed. Retry provisioning to re-send.",
                "فشل إرسال بريد الدعوة. أعد محاولة التجهيز لإعادة الإرسال."),
            [PasswordPolicy] = (
                "The password does not meet the security policy requirements.",
                "كلمة المرور لا تستوفي متطلبات سياسة الأمان."),

            [SearchQueryInvalid] = (
                "The search query is invalid or exceeds the maximum length.",
                "استعلام البحث غير صالح أو يتجاوز الحد الأقصى للطول."),
            [SearchLimitInvalid] = (
                "The search result limit per provider must be between 1 and 20.",
                "يجب أن يكون حد نتائج البحث لكل وحدة بين 1 و20."),
            [SavedViewNotFound] = (
                "The saved view was not found.",
                "العرض المحفوظ غير موجود."),
            [SavedViewForbidden] = (
                "You do not have permission to access or modify this saved view.",
                "ليس لديك صلاحية للوصول إلى هذا العرض المحفوظ أو تعديله."),
            [SavedViewValidationFailed] = (
                "Some saved view fields are invalid.",
                "بعض حقول العرض المحفوظ غير صالحة."),
            [SavedViewPayloadInvalid] = (
                "The saved view state payload must be a valid JSON object within the size limit.",
                "يجب أن تكون بيانات حالة العرض المحفوظ كائن JSON صالحاً ضمن الحد المسموح."),
            [SavedViewNameTaken] = (
                "A saved view with this name already exists in this view scope.",
                "يوجد عرض محفوظ بهذا الاسم مسبقاً في هذا النطاق.")
        };

    public static string English(string code) =>
        Messages.TryGetValue(code, out var text) ? text.En : code;

    public static string Arabic(string code) =>
        Messages.TryGetValue(code, out var text) ? text.Ar : code;
}
