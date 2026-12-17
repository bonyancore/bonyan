import { z } from "zod";
import {
  CURRENCY_PATTERN,
  QUOTE_CHANNELS,
  QUOTE_SPEC_MATCHES,
  isDateOnly,
  isInteger,
  isNonNegativeNumber,
  isPercent,
  isPositiveNumber,
  type QuoteDraft,
} from "./model";

export type RfqFormValidationKey =
  | "validationTitle"
  | "validationDeadline"
  | "validationLines"
  | "validationLineQuantity"
  | "validationInvitations"
  | "validationCurrency"
  | "validationFxRate"
  | "validationReceivedOn"
  | "validationValidUntil"
  | "validationCreditDays"
  | "validationAdvancePct"
  | "validationAmount"
  | "validationLineUnitPrice"
  | "validationLineDiscount"
  | "validationLineVat"
  | "validationLineLeadTime";

export type RfqFormTranslate = (key: RfqFormValidationKey) => string;

export function createRfqSchema(
  t: RfqFormTranslate,
  options: {
    hasPurchaseRequest: boolean;
    selectedLines: ReadonlyArray<{ quantity: string }>;
  },
) {
  return z
    .object({
      title: z
        .string()
        .refine((value) => value.trim().length > 0, t("validationTitle")),
      deadlineAt: z.string().refine((value) => {
        const deadline = new Date(value);
        return (
          !Number.isNaN(deadline.getTime()) &&
          deadline.getTime() >= new Date().getTime() + 60 * 60 * 1000
        );
      }, t("validationDeadline")),
      needByDate: z.string(),
      instructions: z.string(),
      invitations: z
        .array(
          z.object({
            supplierId: z.string(),
            channel: z.string(),
          }),
        )
        .min(1, t("validationInvitations")),
    })
    .superRefine((data, ctx) => {
      const supplierIds = data.invitations
        .map((inv) => inv.supplierId)
        .filter(Boolean);
      if (
        supplierIds.length === 0 ||
        new Set(supplierIds).size !== supplierIds.length
      ) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t("validationInvitations"),
          path: ["invitations"],
        });
      }
      if (!options.hasPurchaseRequest) return;
      if (options.selectedLines.length === 0) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t("validationLines"),
          path: ["lines"],
        });
      }
      for (const line of options.selectedLines) {
        const qty = Number(line.quantity);
        if (!Number.isFinite(qty) || qty <= 0) {
          ctx.addIssue({
            code: z.ZodIssueCode.custom,
            message: t("validationLineQuantity"),
            path: ["lines"],
          });
          break;
        }
      }
    });
}

export function quoteSchema(t: RfqFormTranslate) {
  return z.object({
    supplierQuoteReference: z.string(),
    channel: z.enum(QUOTE_CHANNELS),
    currency: z
      .string()
      .refine((value) => CURRENCY_PATTERN.test(value), t("validationCurrency")),
    fxRate: z.string().refine(isPositiveNumber, t("validationFxRate")),
    receivedOn: z.string().refine(isDateOnly, t("validationReceivedOn")),
    validUntil: z
      .string()
      .refine(
        (value) => value === "" || isDateOnly(value),
        t("validationValidUntil"),
      ),
    creditDays: z.string().refine(isInteger, t("validationCreditDays")),
    advancePct: z.string().refine(isPercent, t("validationAdvancePct")),
    transportAmount: z
      .string()
      .refine(isNonNegativeNumber, t("validationAmount")),
    otherChargesAmount: z
      .string()
      .refine(isNonNegativeNumber, t("validationAmount")),
    discountAmount: z
      .string()
      .refine(isNonNegativeNumber, t("validationAmount")),
    minimumOrderAmount: z
      .string()
      .refine(isNonNegativeNumber, t("validationAmount")),
    vatIncluded: z.boolean(),
    detail: z.string(),
    lines: z.array(
      z.object({
        rfqLineId: z.string().min(1),
        quantity: z.string().refine(isPositiveNumber, t("validationLineQuantity")),
        unitPrice: z.string().refine(isPositiveNumber, t("validationLineUnitPrice")),
        discountPct: z.string().refine(isPercent, t("validationLineDiscount")),
        vatRatePct: z.string().refine(isPercent, t("validationLineVat")),
        specMatch: z.enum(QUOTE_SPEC_MATCHES),
        leadTimeDays: z.string().refine(isInteger, t("validationLineLeadTime")),
      }),
    ),
  }) satisfies z.ZodType<QuoteDraft>;
}
