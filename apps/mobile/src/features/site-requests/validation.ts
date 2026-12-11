import type { DraftLine, SiteRequestDraft } from './draft';
import { cairoToday } from './draft-factory';

export type ValidationKey =
  | 'errors.siteRequestWorkPackageRequired'
  | 'errors.siteRequestNoLines'
  | 'errors.siteRequestItemRequired'
  | 'errors.siteRequestQuantityInvalid'
  | 'errors.siteRequestUnitRequired'
  | 'errors.neededByInPast'
  | 'errors.siteRequestLineDateBeforeHeader'
  | 'errors.siteRequestNotesTooLong'
  | 'errors.siteRequestPriceInvalid'
  | 'errors.siteRequestCostCodeRequired';

export type LineErrors = Partial<Record<'item' | 'quantity' | 'unit' | 'neededBy' | 'price' | 'costCode', ValidationKey>>;

export type DraftErrors = {
  workPackage?: ValidationKey;
  neededByDate?: ValidationKey;
  notes?: ValidationKey;
  lines: Record<string, LineErrors>;
  isValid: boolean;
};

const MAX_LINES = 100;
const MAX_NOTES = 4000;
const MAX_DECIMALS = 4;
const MIN_ITEM_LENGTH = 3;
/**
 * Server ceiling: `amount is > 0m and <= 99_999_999_999_999.9999m`.
 * That bound is not representable as a double, so it is enforced on the
 * decimal string instead of the parsed number.
 */
const MAX_INTEGER_DIGITS = 14;
const MAX_INTEGER_VALUE = '99999999999999';

const QUANTITY_PATTERN = /^\d+(\.\d{1,4})?$/;
const AMOUNT_PATTERN = /^\d+(\.\d{1,4})?$/;

function exceedsCeiling(trimmed: string): boolean {
  const integerPart = trimmed.split('.')[0];
  if (integerPart.length > MAX_INTEGER_DIGITS) return true;
  if (integerPart.length < MAX_INTEGER_DIGITS) return false;
  return integerPart > MAX_INTEGER_VALUE;
}

export function parseAmount(value: string): number | null {
  const trimmed = value.trim();
  if (!AMOUNT_PATTERN.test(trimmed)) return null;
  if (exceedsCeiling(trimmed)) return null;
  const parsed = Number(trimmed);
  if (!Number.isFinite(parsed)) return null;
  if (parsed <= 0) return null;
  return parsed;
}

export function decimalPlaces(value: string): number {
  const dot = value.indexOf('.');
  return dot === -1 ? 0 : value.length - dot - 1;
}

export function isValidQuantity(value: string): boolean {
  const trimmed = value.trim();
  if (!QUANTITY_PATTERN.test(trimmed)) return false;
  if (decimalPlaces(trimmed) > MAX_DECIMALS) return false;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) && parsed > 0;
}

export function validateLine(
  line: DraftLine,
  headerNeededBy: string,
  today: string = cairoToday(),
): LineErrors {
  const errors: LineErrors = {};

  const hasMaterial = Boolean(line.materialId);
  const description = line.itemDescription.trim();
  if (!hasMaterial && description.length < MIN_ITEM_LENGTH) {
    errors.item = 'errors.siteRequestItemRequired';
  }

  if (!isValidQuantity(line.quantity)) {
    errors.quantity = 'errors.siteRequestQuantityInvalid';
  }

  if (!line.unitCode) {
    errors.unit = 'errors.siteRequestUnitRequired';
  }

  if (!line.neededByDate || line.neededByDate < today) {
    errors.neededBy = 'errors.neededByInPast';
  } else if (headerNeededBy && line.neededByDate < headerNeededBy) {
    errors.neededBy = 'errors.siteRequestLineDateBeforeHeader';
  }

  if (!line.costCodeId) {
    errors.costCode = 'errors.siteRequestCostCodeRequired';
  }

  // The price is optional. Validate it only when the requester entered one.
  if (line.estimatedUnitPrice.trim() !== '' && parseAmount(line.estimatedUnitPrice) === null) {
    errors.price = 'errors.siteRequestPriceInvalid';
  }

  return errors;
}

export function validateDraft(draft: SiteRequestDraft, today: string = cairoToday()): DraftErrors {
  const lines: Record<string, LineErrors> = {};

  if (!draft.workPackageId) {
    return {
      workPackage: 'errors.siteRequestWorkPackageRequired',
      lines,
      isValid: false,
    };
  }

  if (!draft.neededByDate || draft.neededByDate < today) {
    return {
      neededByDate: 'errors.neededByInPast',
      lines,
      isValid: false,
    };
  }

  if (draft.notes.length > MAX_NOTES) {
    return {
      notes: 'errors.siteRequestNotesTooLong',
      lines,
      isValid: false,
    };
  }

  if (draft.lines.length === 0 || draft.lines.length > MAX_LINES) {
    return { lines, isValid: false };
  }

  for (const line of draft.lines) {
    const lineErrors = validateLine(line, draft.neededByDate, today);
    if (Object.keys(lineErrors).length > 0) {
      lines[line.key] = lineErrors;
    }
  }

  return { lines, isValid: Object.keys(lines).length === 0 };
}

export function firstInvalidLineKey(errors: DraftErrors): string | null {
  const keys = Object.keys(errors.lines);
  return keys.length > 0 ? keys[0] : null;
}
