import type { RfqDetails, RfqInvitation, RfqQuote } from "./api";

export const RFQ_STATUSES = ["draft", "sent", "closed", "awarded", "cancelled"] as const;
export const QUOTE_CHANNELS = ["email", "phone", "paper", "portal"] as const;
export const QUOTE_SPEC_MATCHES = ["match", "partial", "no_match"] as const;

export type QuoteChannel = (typeof QUOTE_CHANNELS)[number];
export type QuoteSpecMatch = (typeof QUOTE_SPEC_MATCHES)[number];

export const CURRENCY_PATTERN = /^[A-Z]{3}$/;

export interface QuoteDraftLine {
  rfqLineId: string;
  quantity: string;
  unitPrice: string;
  discountPct: string;
  vatRatePct: string;
  specMatch: QuoteSpecMatch;
  leadTimeDays: string;
}

export interface QuoteDraft {
  supplierQuoteReference: string;
  channel: QuoteChannel;
  currency: string;
  fxRate: string;
  receivedOn: string;
  validUntil: string;
  creditDays: string;
  advancePct: string;
  transportAmount: string;
  otherChargesAmount: string;
  discountAmount: string;
  minimumOrderAmount: string;
  vatIncluded: boolean;
  detail: string;
  lines: QuoteDraftLine[];
}

export function isPositiveNumber(value: string): boolean {
  if (!value.trim()) return false;
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed > 0;
}

export function isNonNegativeNumber(value: string): boolean {
  if (!value.trim()) return false;
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed >= 0;
}

export function isPercent(value: string): boolean {
  if (!isNonNegativeNumber(value)) return false;
  return Number(value) <= 100;
}

export function isInteger(value: string): boolean {
  if (!value.trim()) return false;
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed >= 0;
}

export function isDateOnly(value: string): boolean {
  return /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value));
}

export function canInviteRfq(status: string): boolean {
  return status === "draft";
}

export function canSendRfq(status: string): boolean {
  return status === "draft";
}

export function canCaptureQuote(status: string): boolean {
  return status === "sent" || status === "closed";
}

export function canCloseRfq(status: string): boolean {
  return status === "sent";
}

export function canCancelRfq(status: string): boolean {
  return status === "draft" || status === "sent" || status === "closed";
}

export function canFreezeComparison(rfq: Pick<RfqDetails, "status" | "comparison" | "quotes">): boolean {
  if (rfq.status !== "closed" || rfq.comparison.length > 0) return false;
  return rfq.quotes.some((quote) => quote.isCurrent);
}

export function canAwardRfq(rfq: Pick<RfqDetails, "status" | "comparison">): boolean {
  return rfq.status === "closed" && rfq.comparison.length > 0;
}

export function currentQuotes(rfq: Pick<RfqDetails, "quotes">): RfqQuote[] {
  return rfq.quotes.filter((quote) => quote.isCurrent);
}

export function invitedSuppliersWithoutQuote(
  rfq: Pick<RfqDetails, "invitations" | "quotes">,
): RfqInvitation[] {
  const quoted = new Set(currentQuotes(rfq).map((quote) => quote.supplierId));
  return rfq.invitations.filter((invitation) => !quoted.has(invitation.supplierId));
}

export function isCurrentQuote(quote: RfqQuote): boolean {
  return quote.isCurrent;
}

export function quoteLineForRfqLine(quote: RfqQuote, rfqLineId: string) {
  return quote.lines.find((line) => line.rfqLineId === rfqLineId);
}

export type RfqStatusLabelKey =
  | "statusDraft"
  | "statusSent"
  | "statusClosed"
  | "statusAwarded"
  | "statusCancelled";

const STATUS_KEYS: Record<string, RfqStatusLabelKey> = {
  draft: "statusDraft",
  sent: "statusSent",
  closed: "statusClosed",
  awarded: "statusAwarded",
  cancelled: "statusCancelled",
};

export function rfqStatusLabelKey(status: string): RfqStatusLabelKey {
  return STATUS_KEYS[status] ?? "statusDraft";
}

export type ExclusionLabelKey =
  | "exclusionLate"
  | "exclusionNotEligible"
  | "exclusionTooLate"
  | "exclusionSpecNoMatch"
  | "exclusionSpecPartial"
  | "exclusionSupplierBlocked"
  | "exclusionExpired"
  | "exclusionPartialQuantity"
  | "exclusionBelowMinOrder";

const EXCLUSION_KEYS: Record<string, ExclusionLabelKey> = {
  late: "exclusionLate",
  not_eligible: "exclusionNotEligible",
  too_late: "exclusionTooLate",
  spec_no_match: "exclusionSpecNoMatch",
  spec_partial: "exclusionSpecPartial",
  supplier_blocked: "exclusionSupplierBlocked",
  expired: "exclusionExpired",
  partial_quantity: "exclusionPartialQuantity",
  below_min_order: "exclusionBelowMinOrder",
};

export function exclusionLabelKey(reason: string): ExclusionLabelKey | null {
  return EXCLUSION_KEYS[reason] ?? null;
}

export type RfqLabelKey =
  | "statusDraft"
  | "statusSent"
  | "statusClosed"
  | "statusAwarded"
  | "statusCancelled"
  | "invitationInvited"
  | "invitationViewed"
  | "invitationQuoted"
  | "invitationDeclined"
  | "invitationNoResponse"
  | "quoteReceived"
  | "quoteRejected"
  | "quoteSelected"
  | "quoteSuperseded"
  | "channelEmail"
  | "channelPhone"
  | "channelPaper"
  | "channelPortal"
  | "specMatch"
  | "specPartial"
  | "specNoMatch";

const INVITATION_KEYS: Record<string, RfqLabelKey> = {
  invited: "invitationInvited",
  viewed: "invitationViewed",
  quoted: "invitationQuoted",
  declined: "invitationDeclined",
  no_response: "invitationNoResponse",
};

const QUOTE_STATUS_KEYS: Record<string, RfqLabelKey> = {
  received: "quoteReceived",
  rejected: "quoteRejected",
  selected: "quoteSelected",
  superseded: "quoteSuperseded",
};

const CHANNEL_KEYS: Record<string, RfqLabelKey> = {
  email: "channelEmail",
  phone: "channelPhone",
  paper: "channelPaper",
  portal: "channelPortal",
};

const SPEC_MATCH_KEYS: Record<string, RfqLabelKey> = {
  match: "specMatch",
  partial: "specPartial",
  no_match: "specNoMatch",
};

export function invitationStatusLabelKey(status: string): RfqLabelKey {
  return INVITATION_KEYS[status] ?? "invitationInvited";
}

export function quoteStatusLabelKey(status: string): RfqLabelKey {
  return QUOTE_STATUS_KEYS[status] ?? "quoteReceived";
}

export function channelLabelKey(channel: string): RfqLabelKey {
  return CHANNEL_KEYS[channel] ?? "channelEmail";
}

export function specMatchLabelKey(value: string): RfqLabelKey {
  return SPEC_MATCH_KEYS[value] ?? "specMatch";
}

export type QuoteLineField =
  | "quantity"
  | "unitPrice"
  | "discountPct"
  | "vatRatePct"
  | "leadTimeDays";

export type QuoteErrorKey =
  | "validationCurrency"
  | "validationFxRate"
  | "validationReceivedOn"
  | "validationValidUntil"
  | "validationCreditDays"
  | "validationAdvancePct"
  | "validationAmount"
  | "validationLineQuantity"
  | "validationLineUnitPrice"
  | "validationLineDiscount"
  | "validationLineVat"
  | "validationLineLeadTime";

export interface QuoteValidation {
  header: Partial<
    Record<
      "currency" | "fxRate" | "receivedOn" | "validUntil" | "creditDays" | "advancePct" | "transportAmount" | "otherChargesAmount" | "discountAmount" | "minimumOrderAmount",
      QuoteErrorKey
    >
  >;
  lines: Record<number, Partial<Record<QuoteLineField, QuoteErrorKey>>>;
}

export function validateQuoteDraft(draft: QuoteDraft): QuoteValidation {
  const header: QuoteValidation["header"] = {};
  const lines: QuoteValidation["lines"] = {};

  if (!CURRENCY_PATTERN.test(draft.currency)) header.currency = "validationCurrency";
  if (!isPositiveNumber(draft.fxRate)) header.fxRate = "validationFxRate";
  if (!isDateOnly(draft.receivedOn)) header.receivedOn = "validationReceivedOn";
  if (draft.validUntil && !isDateOnly(draft.validUntil)) {
    header.validUntil = "validationValidUntil";
  }
  if (!isInteger(draft.creditDays)) header.creditDays = "validationCreditDays";
  if (!isPercent(draft.advancePct)) header.advancePct = "validationAdvancePct";
  if (!isNonNegativeNumber(draft.transportAmount)) header.transportAmount = "validationAmount";
  if (!isNonNegativeNumber(draft.otherChargesAmount)) header.otherChargesAmount = "validationAmount";
  if (!isNonNegativeNumber(draft.discountAmount)) header.discountAmount = "validationAmount";
  if (!isNonNegativeNumber(draft.minimumOrderAmount)) {
    header.minimumOrderAmount = "validationAmount";
  }

  draft.lines.forEach((line, index) => {
    const lineErrors: Partial<Record<QuoteLineField, QuoteErrorKey>> = {};
    if (!isPositiveNumber(line.quantity)) lineErrors.quantity = "validationLineQuantity";
    if (!isPositiveNumber(line.unitPrice)) lineErrors.unitPrice = "validationLineUnitPrice";
    if (!isPercent(line.discountPct)) lineErrors.discountPct = "validationLineDiscount";
    if (!isPercent(line.vatRatePct)) lineErrors.vatRatePct = "validationLineVat";
    if (!isInteger(line.leadTimeDays)) lineErrors.leadTimeDays = "validationLineLeadTime";
    if (Object.keys(lineErrors).length > 0) lines[index] = lineErrors;
  });

  return { header, lines };
}

export function hasQuoteErrors(validation: QuoteValidation): boolean {
  return (
    Object.keys(validation.header).length > 0 ||
    Object.keys(validation.lines).length > 0
  );
}

export function defaultQuoteDraft(rfq: RfqDetails): QuoteDraft {
  const today = new Date().toISOString().slice(0, 10);
  return {
    supplierQuoteReference: "",
    channel: "email",
    currency: "SAR",
    fxRate: "1",
    receivedOn: today,
    validUntil: "",
    creditDays: "30",
    advancePct: "0",
    transportAmount: "0",
    otherChargesAmount: "0",
    discountAmount: "0",
    minimumOrderAmount: "0",
    vatIncluded: false,
    detail: "",
    lines: rfq.lines.map((line) => ({
      rfqLineId: line.id,
      quantity: String(line.quantity),
      unitPrice: "",
      discountPct: "0",
      vatRatePct: "0",
      specMatch: "match",
      leadTimeDays: "0",
    })),
  };
}

export function quoteDraftFromQuote(rfq: RfqDetails, quote: RfqQuote): QuoteDraft {
  const base = defaultQuoteDraft(rfq);
  return {
    ...base,
    supplierQuoteReference: quote.supplierQuoteReference ?? "",
    channel: (QUOTE_CHANNELS as readonly string[]).includes(quote.channel)
      ? (quote.channel as QuoteChannel)
      : "email",
    currency: quote.currency,
    fxRate: String(quote.fxRate),
    receivedOn: quote.receivedOn,
    validUntil: quote.validUntil ?? "",
    detail: "",
    lines: rfq.lines.map((line) => {
      const existing = quoteLineForRfqLine(quote, line.id);
      return {
        rfqLineId: line.id,
        quantity: existing ? String(existing.quantity) : String(line.quantity),
        unitPrice: existing ? String(existing.unitPrice) : "",
        discountPct: existing ? String(existing.discountPct) : "0",
        vatRatePct: existing ? String(existing.vatRatePct) : "0",
        specMatch: existing
          ? (QUOTE_SPEC_MATCHES as readonly string[]).includes(existing.specMatch)
            ? (existing.specMatch as QuoteSpecMatch)
            : "match"
          : "match",
        leadTimeDays: existing ? String(existing.leadTimeDays) : "0",
      };
    }),
  };
}

export interface CreateRfqValidationInput {
  title: string;
  deadlineAt: string;
  selectedLines: { purchaseRequestLineId: string; quantity: string }[];
  invitations: { supplierId: string }[];
  now?: Date;
}

export function validateCreateRfq(input: CreateRfqValidationInput): {
  title?: "validationTitle";
  deadlineAt?: "validationDeadline";
  lines?: "validationLines";
  invitations?: "validationInvitations";
  invalidLine?: "validationLineQuantity";
} {
  const errors: {
    title?: "validationTitle";
    deadlineAt?: "validationDeadline";
    lines?: "validationLines";
    invitations?: "validationInvitations";
    invalidLine?: "validationLineQuantity";
  } = {};
  if (!input.title.trim()) errors.title = "validationTitle";
  const deadline = new Date(input.deadlineAt);
  const now = input.now ?? new Date();
  if (Number.isNaN(deadline.getTime()) || deadline.getTime() < now.getTime() + 60 * 60 * 1000) {
    errors.deadlineAt = "validationDeadline";
  }
  if (input.selectedLines.length === 0) errors.lines = "validationLines";
  if (input.selectedLines.some((line) => !isPositiveNumber(line.quantity))) {
    errors.invalidLine = "validationLineQuantity";
  }
  const supplierIds = input.invitations.map((inv) => inv.supplierId).filter(Boolean);
  if (supplierIds.length === 0 || new Set(supplierIds).size !== supplierIds.length) {
    errors.invitations = "validationInvitations";
  }
  return errors;
}

export type RfqStatusTone = "neutral" | "info" | "ok" | "warn" | "danger";

export function rfqStatusTone(status: string): RfqStatusTone {
  switch (status) {
    case "sent":
      return "info";
    case "closed":
      return "warn";
    case "awarded":
      return "ok";
    case "cancelled":
      return "neutral";
    default:
      return "neutral";
  }
}

export function invitationStatusTone(status: string): RfqStatusTone {
  switch (status) {
    case "quoted":
      return "ok";
    case "viewed":
      return "info";
    case "declined":
      return "danger";
    default:
      return "neutral";
  }
}

export function quoteStatusTone(status: string): RfqStatusTone {
  switch (status) {
    case "selected":
      return "ok";
    case "rejected":
      return "danger";
    case "superseded":
      return "neutral";
    default:
      return "info";
  }
}
