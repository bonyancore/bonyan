import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import type { SiteRequestDraft } from '@/features/site-requests/draft';
import { cairoToday, newDraft, newDraftLine } from '@/features/site-requests/draft-factory';
import {
  firstInvalidLineKey,
  isValidQuantity,
  parseAmount,
  validateDraft,
  validateLine,
} from '@/features/site-requests/validation';

const TODAY = '2026-12-11';
const COST = '33333333-3333-3333-3333-333333333333';

function validLine(neededBy = TODAY) {
  return {
    ...newDraftLine('line-1', neededBy),
    itemDescription: 'Cement bags',
    quantity: '12',
    unitCode: 'BAG',
    costCodeId: COST,
    estimatedUnitPrice: '45.5',
  };
}

function validDraft(): SiteRequestDraft {
  return {
    ...newDraft('p1', { clientRequestId: 'client-1', idempotencyKey: 'idem-1' }, TODAY),
    workPackageId: 'wp-1',
    lines: [validLine()],
  };
}

describe('cairoToday', () => {
  it('formats as YYYY-MM-DD in Cairo time', () => {
    assert.match(cairoToday(new Date('2026-12-11T12:00:00Z')), /^\d{4}-\d{2}-\d{2}$/);
  });

  it('rolls to the next day for a late-evening UTC timestamp in Cairo', () => {
    assert.equal(cairoToday(new Date('2026-12-11T22:30:00Z')), '2026-12-12');
  });
});

describe('quantity rules mirror the server', () => {
  it('accepts positive values with up to 4 decimals', () => {
    assert.equal(isValidQuantity('1'), true);
    assert.equal(isValidQuantity('0.0001'), true);
    assert.equal(isValidQuantity('12.5'), true);
  });

  it('rejects zero, negatives and more than 4 decimals', () => {
    assert.equal(isValidQuantity('0'), false);
    assert.equal(isValidQuantity('-1'), false);
    assert.equal(isValidQuantity('1.00001'), false);
  });

  it('rejects non-numeric and empty input', () => {
    assert.equal(isValidQuantity(''), false);
    assert.equal(isValidQuantity('abc'), false);
    assert.equal(isValidQuantity('1,5'), false);
  });
});

describe('amount rules mirror ValidStoredAmount', () => {
  it('requires a value greater than zero', () => {
    assert.equal(parseAmount('45.5'), 45.5);
    assert.equal(parseAmount('0'), null);
    assert.equal(parseAmount('0.00'), null);
    assert.equal(parseAmount('-5'), null);
  });

  it('rejects more than 4 decimals', () => {
    assert.equal(parseAmount('1.00001'), null);
  });

  it('rejects values above the server ceiling', () => {
    assert.equal(parseAmount('100000000000000'), null);
    assert.equal(parseAmount('99999999999999.9999'), 99999999999999.9999);
    assert.equal(parseAmount('999999999999999'), null);
  });

  it('rejects empty and malformed input', () => {
    assert.equal(parseAmount(''), null);
    assert.equal(parseAmount('free'), null);
  });
});

describe('validateLine', () => {
  it('passes a complete line', () => {
    assert.deepEqual(validateLine(validLine(), TODAY, TODAY), {});
  });

  it('requires a description of at least 3 characters when there is no material', () => {
    const line = { ...validLine(), itemDescription: 'ab' };
    assert.equal(validateLine(line, TODAY, TODAY).item, 'errors.siteRequestItemRequired');
  });

  it('does not require a description when a material is chosen', () => {
    const line = { ...validLine(), materialId: 'mat-1', itemDescription: '' };
    assert.equal(validateLine(line, TODAY, TODAY).item, undefined);
  });

  it('requires a unit', () => {
    const line = { ...validLine(), unitCode: null };
    assert.equal(validateLine(line, TODAY, TODAY).unit, 'errors.siteRequestUnitRequired');
  });

  it('requires a cost code', () => {
    const line = { ...validLine(), costCodeId: null };
    assert.equal(validateLine(line, TODAY, TODAY).costCode, 'errors.siteRequestCostCodeRequired');
  });

  it('accepts a line with no price at all', () => {
    const line = { ...validLine(), estimatedUnitPrice: '' };
    assert.equal(validateLine(line, TODAY, TODAY).price, undefined);
  });

  it('rejects a price that was entered but is not greater than zero', () => {
    const line = { ...validLine(), estimatedUnitPrice: '0' };
    assert.equal(validateLine(line, TODAY, TODAY).price, 'errors.siteRequestPriceInvalid');
  });

  it('rejects a line date before today in Cairo', () => {
    const line = validLine('2026-12-10');
    assert.equal(validateLine(line, TODAY, TODAY).neededBy, 'errors.neededByInPast');
  });

  it('rejects a line date before the header date', () => {
    const line = validLine('2026-12-12');
    assert.equal(
      validateLine(line, '2026-12-15', TODAY).neededBy,
      'errors.siteRequestLineDateBeforeHeader',
    );
  });

  it('accepts a line date equal to the header date', () => {
    assert.equal(validateLine(validLine('2026-12-15'), '2026-12-15', TODAY).neededBy, undefined);
  });
});

describe('validateDraft', () => {
  it('passes a complete draft', () => {
    const result = validateDraft(validDraft(), TODAY);
    assert.equal(result.isValid, true);
    assert.deepEqual(result.lines, {});
  });

  it('requires a work package', () => {
    const result = validateDraft({ ...validDraft(), workPackageId: null }, TODAY);
    assert.equal(result.isValid, false);
    assert.equal(result.workPackage, 'errors.siteRequestWorkPackageRequired');
  });

  it('rejects a header date in the past', () => {
    const draft = { ...validDraft(), neededByDate: '2026-12-01', lines: [validLine('2026-12-01')] };
    const result = validateDraft(draft, TODAY);
    assert.equal(result.isValid, false);
    assert.equal(result.neededByDate, 'errors.neededByInPast');
  });

  it('rejects notes over 4000 characters', () => {
    const result = validateDraft({ ...validDraft(), notes: 'x'.repeat(4001) }, TODAY);
    assert.equal(result.isValid, false);
    assert.equal(result.notes, 'errors.siteRequestNotesTooLong');
  });

  it('accepts notes of exactly 4000 characters', () => {
    const result = validateDraft({ ...validDraft(), notes: 'x'.repeat(4000) }, TODAY);
    assert.equal(result.isValid, true);
  });

  it('reports every invalid line by key', () => {
    const draft = {
      ...validDraft(),
      lines: [
        { ...validLine(), quantity: '0' },
        { ...validLine(), key: 'line-2', unitCode: null },
      ],
    };
    const result = validateDraft(draft, TODAY);
    assert.equal(result.isValid, false);
    assert.ok(result.lines['line-1'].quantity);
    assert.ok(result.lines['line-2'].unit);
    assert.equal(firstInvalidLineKey(result), 'line-1');
  });

  it('rejects an empty line list', () => {
    const result = validateDraft({ ...validDraft(), lines: [] }, TODAY);
    assert.equal(result.isValid, false);
  });
});
