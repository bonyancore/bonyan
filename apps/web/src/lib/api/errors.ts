import { ApiError } from "./client";

export const PLATFORM_ERROR_KEYS = {
  "platform.dead_message_not_found": "platform.dead_message_not_found",
  "platform.dead_letter_resolved": "platform.dead_letter_resolved",
  "platform.invalid_pagination": "platform.invalid_pagination",
  "platform.invalid_filter": "platform.invalid_filter",
  "platform.financial_event_requires_operator": "platform.financial_event_requires_operator",
  "platform.idempotency_key_required": "platform.idempotency_key_required",
  "platform.idempotency_key_invalid": "platform.idempotency_key_invalid",
  "platform.idempotency_key_reuse": "platform.idempotency_key_reuse",
  "platform.request_in_progress": "platform.request_in_progress",
  "platform.idempotency_replay_too_large": "platform.idempotency_replay_too_large",
  "platform.precondition_required": "platform.precondition_required",
  "platform.precondition_failed": "platform.precondition_failed",
  "platform.request_too_large": "platform.request_too_large",
  "platform.number_series_not_found": "platform.number_series_not_found",
  "platform.series_locked": "platform.series_locked",
  "platform.series_start_conflict": "platform.series_start_conflict",
  "platform.number_project_required": "platform.number_project_required",
  "platform.number_collision": "platform.number_collision",
  "platform.number_busy": "platform.number_busy",
  "platform.number_format_invalid": "platform.number_format_invalid",
  "platform.import_type_unknown": "platform.import_type_unknown",
  "platform.import_too_many_rows": "platform.import_too_many_rows",
  "platform.import_has_errors": "platform.import_has_errors",
  "platform.import_invalid_state": "platform.import_invalid_state",
  "platform.import_batch_limit": "platform.import_batch_limit",
  "platform.import_verification_required": "platform.import_verification_required",
  "platform.import_not_found": "platform.import_not_found",
  "platform.import_mapping_incomplete": "platform.import_mapping_incomplete",
  "platform.file_storage_unavailable": "platform.file_storage_unavailable",
  "platform.file_state_invalid": "platform.file_state_invalid",
  "platform.file_not_found": "platform.file_not_found",
  "platform.file_too_large": "platform.file_too_large",
  "platform.file_type_not_allowed": "platform.file_type_not_allowed",
  "platform.file_size_mismatch": "platform.file_size_mismatch",
  "platform.file_quarantined": "platform.file_quarantined",
  "platform.file_not_available": "platform.file_not_available",
  "platform.file_access_denied": "platform.file_access_denied",
  "platform.file_in_use": "platform.file_in_use",
  "platform.file_legal_hold": "platform.file_legal_hold",
  "platform.upload_expired": "platform.upload_expired",
  "platform.upload_incomplete": "platform.upload_incomplete",
  "platform.file_scan_unavailable": "platform.file_scan_unavailable",
  "platform.approval_no_policy": "platform.approval_no_policy",
  "platform.approval_policy_overlap": "platform.approval_policy_overlap",
  "platform.approval_not_found": "platform.approval_not_found",
  "platform.approval_already_decided": "platform.approval_already_decided",
  "platform.approval_self_approval_denied": "platform.approval_self_approval_denied",
  "platform.approval_not_approver": "platform.approval_not_approver",
  "platform.approval_reason_required": "platform.approval_reason_required",
  "platform.approval_invalid_state": "platform.approval_invalid_state",
  "platform.notification_not_found": "platform.notification_not_found",
  "platform.notification_preference_invalid": "platform.notification_preference_invalid",
  "platform.notification_template_not_found": "platform.notification_template_not_found",
  "platform.notification_template_invalid": "platform.notification_template_invalid",
  "platform.notification_link_invalid": "platform.notification_link_invalid",
  "platform.notification_param_invalid": "platform.notification_param_invalid",
  "platform.not_found": "platform.not_found",
  "platform.role_system_immutable": "platform.role_system_immutable",
  "platform.role_in_use": "platform.role_in_use",
  "platform.role_code_taken": "platform.role_code_taken",
  "platform.last_tenant_admin": "platform.last_tenant_admin",
  "platform.permission_plan_blocked": "platform.permission_plan_blocked",
  "platform.sensitive_reason_required": "platform.sensitive_reason_required",
  "platform.system_role_missing": "platform.system_role_missing",
  "platform.validation_failed": "platform.validation_failed",
  "platform.member_exists": "platform.member_exists",
  "platform.forbidden": "platform.forbidden",
  "platform.module_not_enabled": "platform.module_not_enabled",
  "platform.module_read_only": "platform.module_read_only",
  "platform.dependency_missing": "platform.dependency_missing",
  "platform.foundation_module_immutable": "platform.foundation_module_immutable",
  "platform.limit_reached": "platform.limit_reached",
  "platform.tenant_code_taken": "platform.tenant_code_taken",
  "platform.tenant_name_required": "platform.tenant_name_required",
  "platform.tenant_provisioning": "platform.tenant_provisioning",
  "platform.tenant_provisioning_invalid_state": "platform.tenant_provisioning_invalid_state",
  "platform.user_email_taken": "platform.user_email_taken",
  "platform.plan_not_found": "platform.plan_not_found",
  "platform.plan_code_taken": "platform.plan_code_taken",
  "platform.plan_unavailable": "platform.plan_unavailable",
  "platform.plan_in_use": "platform.plan_in_use",
  "platform.downgrade_exceeds_usage": "platform.downgrade_exceeds_usage",
  "platform.downgrade_review_not_found": "platform.downgrade_review_not_found",
  "platform.downgrade_review_invalid_state": "platform.downgrade_review_invalid_state",
  "platform.usage_verification_unavailable": "platform.usage_verification_unavailable",
  "platform.operator_invalid_credentials": "platform.operator_invalid_credentials",
  "platform.operator_mfa_required": "platform.operator_mfa_required",
  "platform.operator_mfa_not_enrolled": "platform.operator_mfa_not_enrolled",
  "platform.operator_mfa_invalid_code": "platform.operator_mfa_invalid_code",
  "platform.operator_mfa_already_enrolled": "platform.operator_mfa_already_enrolled",
  "platform.invalid_credentials": "platform.invalid_credentials",
  "platform.account_locked": "platform.account_locked",
  "platform.tenant_suspended": "platform.tenant_suspended",
  "platform.token_revoked": "platform.token_revoked",
  "platform.token_invalid": "platform.token_invalid",
  "platform.email_delivery_failed": "platform.email_delivery_failed",
  "platform.token_expired": "platform.token_expired",
  "platform.user_not_found": "platform.user_not_found",
  "platform.password_policy": "platform.password_policy",
} as const;

/**
 * Planning module error codes. Backend codes are `planning.<code>`; the i18n slug drops
 * the module prefix, exactly like the platform map above.
 */
export const PLANNING_ERROR_KEYS = {
  "planning.site_request_invalid": "planning.site_request_invalid",
  "planning.site_request_no_lines": "planning.site_request_no_lines",
  "planning.site_request_line_invalid": "planning.site_request_line_invalid",
  "planning.site_request_currency_invalid": "planning.site_request_currency_invalid",
  "planning.site_request_not_found": "planning.site_request_not_found",
  "planning.site_request_wrong_state": "planning.site_request_wrong_state",
  "planning.site_request_self_confirm": "planning.site_request_self_confirm",
  "planning.site_request_all_lines_rejected": "planning.site_request_all_lines_rejected",
  "planning.site_request_duplicate": "planning.site_request_duplicate",
  "planning.needed_by_in_past": "planning.needed_by_in_past",
} as const;

export type PlatformErrorCode = keyof typeof PLATFORM_ERROR_KEYS;
export type PlanningErrorCode = keyof typeof PLANNING_ERROR_KEYS;
export type PlatformErrorTranslationKey =
  | (typeof PLATFORM_ERROR_KEYS)[PlatformErrorCode]
  | (typeof PLANNING_ERROR_KEYS)[PlanningErrorCode]
  | "http.network"
  | "http.timeout"
  | "http.400"
  | "http.401"
  | "http.403"
  | "http.404"
  | "http.409"
  | "http.412"
  | "http.422"
  | "http.423"
  | "http.428"
  | "http.429"
  | "http.500"
  | "http.unknown";

const HTTP_STATUS_FALLBACKS: Record<number, PlatformErrorTranslationKey> = {
  0: "http.network",
  400: "http.400",
  401: "http.401",
  403: "http.403",
  404: "http.404",
  408: "http.timeout",
  409: "http.409",
  412: "http.412",
  422: "http.422",
  423: "http.423",
  428: "http.428",
  429: "http.429",
};

export function isPlatformErrorCode(code: string | undefined): code is PlatformErrorCode {
  return typeof code === "string" && code in PLATFORM_ERROR_KEYS;
}

export function isPlanningErrorCode(code: string | undefined): code is PlanningErrorCode {
  return typeof code === "string" && code in PLANNING_ERROR_KEYS;
}

export function resolveErrorKey(error: unknown): PlatformErrorTranslationKey {
  if (error instanceof ApiError) {
    const code = error.code ?? error.problem.code;
    if (isPlatformErrorCode(code)) {
      return PLATFORM_ERROR_KEYS[code];
    }
    if (isPlanningErrorCode(code)) {
      return PLANNING_ERROR_KEYS[code];
    }
    if (error.status in HTTP_STATUS_FALLBACKS) {
      return HTTP_STATUS_FALLBACKS[error.status];
    }
    if (error.status >= 500) {
      return "http.500";
    }
    return "http.unknown";
  }
  return "http.unknown";
}

export function getRetryAfterSeconds(error: unknown): number | undefined {
  if (error instanceof ApiError) {
    return error.retryAfter;
  }
  return undefined;
}
