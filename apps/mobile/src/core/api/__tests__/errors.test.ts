import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { ApiError, NetworkError, PreconditionFailedError, RateLimitError } from '../client';
import { describeError } from '../errors';
import { ar } from '../../i18n/locales/ar';
import { en } from '../../i18n/locales/en';

function resolve(resources: unknown, path: string): unknown {
  return path.split('.').reduce<unknown>((node, part) => {
    if (node && typeof node === 'object' && part in node) {
      return (node as Record<string, unknown>)[part];
    }
    return undefined;
  }, resources);
}

describe('describeError', () => {
  it('maps a known backend code to its i18n key', () => {
    const error = new ApiError(400, {
      code: 'planning.site_request_line_invalid',
      detail: 'Line is invalid.',
    });
    const result = describeError(error);
    assert.equal(result.key, 'errors.siteRequestLineInvalid');
    assert.equal(result.serverMessage, 'Line is invalid.');
  });

  it('falls back to the status key for an unknown code', () => {
    const error = new ApiError(403, { code: 'planning.something_new' });
    assert.equal(describeError(error).key, 'errors.forbidden');
  });

  it('maps 412 to the precondition key', () => {
    const error = new PreconditionFailedError({ code: 'platform.precondition_failed' }, '"v3"');
    assert.equal(describeError(error).key, 'errors.preconditionFailed');
  });

  it('maps 429 to the rate-limit key and keeps the retry delay', () => {
    const error = new RateLimitError({ code: 'platform.rate_limited' }, 45);
    const result = describeError(error);
    assert.equal(result.key, 'errors.rateLimited');
    assert.equal(result.retryAfterSeconds, 45);
  });

  it('distinguishes offline from timeout', () => {
    assert.equal(describeError(new NetworkError('offline')).key, 'errors.offline');
    assert.equal(
      describeError(new NetworkError('timeout', { isTimeout: true })).key,
      'errors.timeout',
    );
  });

  it('maps an unknown failure to the generic key', () => {
    assert.equal(describeError(new Error('boom')).key, 'errors.unexpected');
  });
});

describe('error locale coverage', () => {
  const codes = [
    'platform.invalid_credentials',
    'platform.account_locked',
    'platform.tenant_suspended',
    'platform.forbidden',
    'platform.module_not_enabled',
    'platform.module_read_only',
    'platform.precondition_failed',
    'platform.idempotency_key_required',
    'platform.idempotency_key_invalid',
    'platform.idempotency_key_reuse',
    'planning.site_request_invalid',
    'planning.site_request_currency_invalid',
    'planning.site_request_no_lines',
    'planning.site_request_line_invalid',
    'planning.site_request_wrong_state',
    'planning.site_request_self_confirm',
    'planning.site_request_all_lines_rejected',
    'planning.site_request_duplicate',
    'planning.site_request_not_found',
    'planning.needed_by_in_past',
    'planning.reason_required',
    'planning.activity_reference_invalid',
  ];

  it('resolves every mapped code to a string in English and Arabic', () => {
    for (const code of codes) {
      const { key } = describeError(new ApiError(400, { code }));
      const english = resolve(en, key);
      const arabic = resolve(ar, key);
      assert.equal(typeof english, 'string', `${code} missing English text`);
      assert.equal(typeof arabic, 'string', `${code} missing Arabic text`);
      assert.ok((english as string).length > 0, `${code} has empty English text`);
      assert.ok((arabic as string).length > 0, `${code} has empty Arabic text`);
    }
  });

  it('keeps the Arabic error block written in Arabic script', () => {
    const arabicText = resolve(ar, 'errors.siteRequestLineInvalid') as string;
    assert.match(arabicText, /[\u0600-\u06FF]/);
  });
});
