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
  "platform.approval_duplicate_vote": "platform.approval_duplicate_vote",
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
  "platform.task_not_found": "platform.task_not_found",
  "platform.task_invalid_transition": "platform.task_invalid_transition",
  "platform.task_forbidden": "platform.task_forbidden",
  "platform.task_assignee_invalid": "platform.task_assignee_invalid",
  "platform.task_project_invalid": "platform.task_project_invalid",
  "platform.task_snooze_invalid": "platform.task_snooze_invalid",
  "platform.task_source_invalid": "platform.task_source_invalid",
  "platform.task_validation_failed": "platform.task_validation_failed",
  "platform.task_invalid_filter": "platform.task_invalid_filter",
  "platform.comment_not_found": "platform.comment_not_found",
  "platform.comment_invalid": "platform.comment_invalid",
  "platform.comment_forbidden": "platform.comment_forbidden",
  "platform.comment_edit_window_closed": "platform.comment_edit_window_closed",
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

export const PROCUREMENT_ERROR_KEYS = {
  "procurement.amendment_exists": "procurement.amendment_exists",
  "procurement.approver_separation_of_duties": "procurement.approver_separation_of_duties",
  "procurement.award_override_reason_required": "procurement.award_override_reason_required",
  "procurement.award_reason_required": "procurement.award_reason_required",
  "procurement.comparison_already_frozen": "procurement.comparison_already_frozen",
  "procurement.comparison_frozen": "procurement.comparison_frozen",
  "procurement.comparison_required": "procurement.comparison_required",
  "procurement.deadline_in_past": "procurement.deadline_in_past",
  "procurement.file_evidence_unavailable": "procurement.file_evidence_unavailable",
  "procurement.no_quotes": "procurement.no_quotes",
  "procurement.payment_allocation_invalid": "procurement.payment_allocation_invalid",
  "procurement.payment_bank_account_unverified": "procurement.payment_bank_account_unverified",
  "procurement.payment_currency_mismatch": "procurement.payment_currency_mismatch",
  "procurement.payment_exceeds_invoice_balance": "procurement.payment_exceeds_invoice_balance",
  "procurement.payment_execution_period_closed": "procurement.payment_execution_period_closed",
  "procurement.payment_invoice_not_approved": "procurement.payment_invoice_not_approved",
  "procurement.payment_invoice_not_payable": "procurement.payment_invoice_not_payable",
  "procurement.payment_supplier_blocked": "procurement.payment_supplier_blocked",
  "procurement.period_closed": "procurement.period_closed",
  "procurement.po_cancel_reason_required": "procurement.po_cancel_reason_required",
  "procurement.po_change_reason_required": "procurement.po_change_reason_required",
  "procurement.po_discount_invalid": "procurement.po_discount_invalid",
  "procurement.po_has_invoices": "procurement.po_has_invoices",
  "procurement.po_has_receipts": "procurement.po_has_receipts",
  "procurement.po_not_amendable": "procurement.po_not_amendable",
  "procurement.po_not_approved": "procurement.po_not_approved",
  "procurement.po_not_cancellable": "procurement.po_not_cancellable",
  "procurement.po_not_editable": "procurement.po_not_editable",
  "procurement.po_over_budget": "procurement.po_over_budget",
  "procurement.purchase_order_not_found": "procurement.purchase_order_not_found",
  "procurement.purchase_request_budget_hard_block": "procurement.purchase_request_budget_hard_block",
  "procurement.purchase_request_invalid_transition": "procurement.purchase_request_invalid_transition",
  "procurement.purchase_request_not_found": "procurement.purchase_request_not_found",
  "procurement.purchase_request_not_orderable": "procurement.purchase_request_not_orderable",
  "procurement.quote_exists_use_revise": "procurement.quote_exists_use_revise",
  "procurement.quote_expired": "procurement.quote_expired",
  "procurement.receipt_attachment_unusable": "procurement.receipt_attachment_unusable",
  "procurement.receipt_lines_required": "procurement.receipt_lines_required",
  "procurement.rfq_cancel_reason_required": "procurement.rfq_cancel_reason_required",
  "procurement.rfq_closed_late_capture_denied": "procurement.rfq_closed_late_capture_denied",
  "procurement.rfq_not_editable": "procurement.rfq_not_editable",
  "procurement.rfq_not_found": "procurement.rfq_not_found",
  "procurement.rfq_not_open": "procurement.rfq_not_open",
  "procurement.rfq_not_ready_to_close": "procurement.rfq_not_ready_to_close",
  "procurement.rfq_supplier_already_invited": "procurement.rfq_supplier_already_invited",
  "procurement.rfq_supplier_not_eligible": "procurement.rfq_supplier_not_eligible",
  "procurement.rfq_supplier_not_invited": "procurement.rfq_supplier_not_invited",
  "procurement.supplier_not_eligible": "procurement.supplier_not_eligible",
  "procurement.supplier_not_found": "procurement.supplier_not_found",
  "procurement.supplier_status_invalid_transition": "procurement.supplier_status_invalid_transition",
  "procurement.goods_receipt_not_found": "procurement.goods_receipt_not_found",
  "procurement.return_note_input_invalid": "procurement.return_note_input_invalid",
  "procurement.return_note_not_found": "procurement.return_note_not_found",
  "procurement.return_note_receipt_not_posted": "procurement.return_note_receipt_not_posted",
  "procurement.return_note_project_mismatch": "procurement.return_note_project_mismatch",
  "procurement.return_note_receipt_line_invalid": "procurement.return_note_receipt_line_invalid",
  "procurement.return_note_po_line_mismatch": "procurement.return_note_po_line_mismatch",
  "procurement.return_note_list_filter_invalid": "procurement.return_note_list_filter_invalid",
} as const;

export const CONTRACTS_ERROR_KEYS = {
  "contracts.contract_not_found": "contracts.contract_not_found",
  "contracts.version_not_found": "contracts.version_not_found",
  "contracts.boq_item_not_found": "contracts.boq_item_not_found",
  "contracts.project_not_found": "contracts.project_not_found",
  "contracts.project_access_denied": "contracts.project_access_denied",
  "contracts.header_invalid": "contracts.header_invalid",
  "contracts.invalid_transition": "contracts.invalid_transition",
  "contracts.contract_not_active": "contracts.contract_not_active",
  "contracts.sheet_not_verified": "contracts.sheet_not_verified",
  "contracts.period_sequence_broken": "contracts.period_sequence_broken",
  "contracts.application_open_exists": "contracts.application_open_exists",
  "contracts.application_not_found": "contracts.application_not_found",
  "contracts.application_frozen": "contracts.application_frozen",
  "contracts.progress_not_verified": "contracts.progress_not_verified",
  "contracts.over_boq_not_acknowledged": "contracts.over_boq_not_acknowledged",
  "contracts.application_changed_since_review": "contracts.application_changed_since_review",
  "contracts.self_approval_not_allowed": "contracts.self_approval_not_allowed",
  "contracts.not_returned": "contracts.not_returned",
  "contracts.already_certified": "contracts.already_certified",
  "contracts.certificate_not_found": "contracts.certificate_not_found",
  "contracts.certificate_difference_missing": "contracts.certificate_difference_missing",
  "contracts.difference_sum_mismatch": "contracts.difference_sum_mismatch",
  "contracts.release_gate_not_met": "contracts.release_gate_not_met",
  "contracts.release_exceeds_balance": "contracts.release_exceeds_balance",
  "contracts.release_stage_taken": "contracts.release_stage_taken",
  "contracts.release_not_approved": "contracts.release_not_approved",
  "contracts.retention_release_not_found": "contracts.retention_release_not_found",
  "contracts.retention_rule_invalid": "contracts.retention_rule_invalid",
  "contracts.change_reason_required": "contracts.change_reason_required",
  "contracts.sheet_not_found": "contracts.sheet_not_found",
  "contracts.sheet_not_editable": "contracts.sheet_not_editable",
  "contracts.boq_item_unmapped": "contracts.boq_item_unmapped",
  "contracts.calc_invalid_input": "contracts.calc_invalid_input",
  "contracts.if_match_required": "contracts.if_match_required",
  "contracts.if_match_invalid": "contracts.if_match_invalid",
  "contracts.etag_mismatch": "contracts.etag_mismatch",
  "contracts.tenant_required": "contracts.tenant_required",
} as const;

export const CASH_ERROR_KEYS = {
  "cash.receivable_not_found": "cash.receivable_not_found",
  "cash.already_received": "cash.already_received",
  "cash.payable_not_found": "cash.payable_not_found",
  "cash.already_paid": "cash.already_paid",
  "cash.payable_not_open": "cash.payable_not_open",
  "cash.payable_disputed": "cash.payable_disputed",
  "cash.dispute_reason_required": "cash.dispute_reason_required",
  "cash.planned_date_in_past": "cash.planned_date_in_past",
  "cash.planned_reason_required": "cash.planned_reason_required",
  "cash.no_proposed_plan": "cash.no_proposed_plan",
  "cash.invalid_probability": "cash.invalid_probability",
  "cash.invalid_priority": "cash.invalid_priority",
  "cash.invalid_opening_balance": "cash.invalid_opening_balance",
  "cash.invalid_opening_balance_currency": "cash.invalid_opening_balance_currency",
  "cash.invalid_opening_balance_date": "cash.invalid_opening_balance_date",
  "cash.invalid_pagination": "cash.invalid_pagination",
  "cash.duplicate_source": "cash.duplicate_source",
} as const;

export type PlatformErrorCode = keyof typeof PLATFORM_ERROR_KEYS;
export type PlanningErrorCode = keyof typeof PLANNING_ERROR_KEYS;
export type ProcurementErrorCode = keyof typeof PROCUREMENT_ERROR_KEYS;
export type ContractsErrorCode = keyof typeof CONTRACTS_ERROR_KEYS;
export type CashErrorCode = keyof typeof CASH_ERROR_KEYS;
export type PlatformErrorTranslationKey =
  | (typeof PLATFORM_ERROR_KEYS)[PlatformErrorCode]
  | (typeof PLANNING_ERROR_KEYS)[PlanningErrorCode]
  | (typeof PROCUREMENT_ERROR_KEYS)[ProcurementErrorCode]
  | (typeof CONTRACTS_ERROR_KEYS)[ContractsErrorCode]
  | (typeof CASH_ERROR_KEYS)[CashErrorCode]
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

export function isProcurementErrorCode(code: string | undefined): code is ProcurementErrorCode {
  return typeof code === "string" && code in PROCUREMENT_ERROR_KEYS;
}

export function isCashErrorCode(code: string | undefined): code is CashErrorCode {
  return typeof code === "string" && code in CASH_ERROR_KEYS;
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
    if (isProcurementErrorCode(code)) {
      return PROCUREMENT_ERROR_KEYS[code];
    }
    if (typeof code === "string" && code in CONTRACTS_ERROR_KEYS) {
      return CONTRACTS_ERROR_KEYS[code as ContractsErrorCode];
    }
    if (isCashErrorCode(code)) {
      return CASH_ERROR_KEYS[code];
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

/**
 * Extract field-level validation messages from a server Problem Details response.
 * Returns an empty object when no field errors are present.
 */
export function extractServerValidationErrors(
  error: unknown,
): Record<string, string[]> {
  if (error instanceof ApiError) {
    if (error.problem.errors && typeof error.problem.errors === "object") {
      return error.problem.errors;
    }
    if (error.problem.detail) {
      return { _form: [error.problem.detail] };
    }
  }
  return {};
}

/**
 * Flatten extracted validation errors into a single message per field.
 */
export function flattenServerValidationErrors(
  errors: Record<string, string[]>,
): Record<string, string> {
  const result: Record<string, string> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages) && messages.length > 0) {
      result[field] = messages.join(" ");
    }
  }
  return result;
}
