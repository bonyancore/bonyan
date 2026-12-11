import { ApiError, NetworkError, PreconditionFailedError, RateLimitError } from './client';

export type ErrorKey = `errors.${string}`;

const CODE_KEYS: Record<string, ErrorKey> = {
  'platform.invalid_credentials': 'errors.invalidCredentials',
  'platform.account_locked': 'errors.accountLocked',
  'platform.tenant_suspended': 'errors.tenantSuspended',
  'platform.forbidden': 'errors.forbidden',
  'platform.module_not_enabled': 'errors.moduleNotEnabled',
  'platform.module_read_only': 'errors.moduleReadOnly',
  'platform.precondition_failed': 'errors.preconditionFailed',
  'platform.idempotency_key_required': 'errors.idempotencyKeyRequired',
  'platform.idempotency_key_invalid': 'errors.idempotencyKeyInvalid',
  'platform.idempotency_key_reuse': 'errors.idempotencyKeyReuse',
  'planning.site_request_invalid': 'errors.siteRequestInvalid',
  'planning.site_request_currency_invalid': 'errors.siteRequestCurrencyInvalid',
  'planning.site_request_no_lines': 'errors.siteRequestNoLines',
  'planning.site_request_line_invalid': 'errors.siteRequestLineInvalid',
  'planning.site_request_wrong_state': 'errors.siteRequestWrongState',
  'planning.site_request_self_confirm': 'errors.siteRequestSelfConfirm',
  'planning.site_request_all_lines_rejected': 'errors.siteRequestAllLinesRejected',
  'planning.site_request_duplicate': 'errors.siteRequestDuplicate',
  'planning.site_request_not_found': 'errors.siteRequestNotFound',
  'planning.needed_by_in_past': 'errors.neededByInPast',
  'planning.reason_required': 'errors.reasonRequired',
  'planning.activity_reference_invalid': 'errors.activityReferenceInvalid',
};

const STATUS_KEYS: Record<number, ErrorKey> = {
  401: 'errors.sessionExpired',
  403: 'errors.forbidden',
  404: 'errors.notFound',
  409: 'errors.conflict',
  412: 'errors.preconditionFailed',
  423: 'errors.accountLocked',
  429: 'errors.rateLimited',
  500: 'errors.serverError',
  503: 'errors.serverError',
};

export type ErrorPresentation = {
  key: ErrorKey;
  serverMessage: string | null;
  retryAfterSeconds: number | null;
};

export function describeError(error: unknown): ErrorPresentation {
  if (error instanceof NetworkError) {
    return {
      key: error.isTimeout ? 'errors.timeout' : 'errors.offline',
      serverMessage: null,
      retryAfterSeconds: null,
    };
  }

  if (error instanceof RateLimitError) {
    return {
      key: 'errors.rateLimited',
      serverMessage: error.problem.detail ?? null,
      retryAfterSeconds: error.retryAfterSeconds,
    };
  }

  if (error instanceof PreconditionFailedError) {
    return {
      key: 'errors.preconditionFailed',
      serverMessage: error.problem.detail ?? null,
      retryAfterSeconds: null,
    };
  }

  if (error instanceof ApiError) {
    const code = error.code;
    const byCode = code ? CODE_KEYS[code] : undefined;
    return {
      key: byCode ?? STATUS_KEYS[error.status] ?? 'errors.unexpected',
      serverMessage: error.problem.detail ?? null,
      retryAfterSeconds: null,
    };
  }

  return { key: 'errors.unexpected', serverMessage: null, retryAfterSeconds: null };
}
