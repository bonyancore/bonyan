import { zodResolver } from "@hookform/resolvers/zod";
import { describe, expect, it } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { fieldArrayErrorMessage } from "@/lib/validation/form";
import {
  createRfqSchema,
  quoteSchema,
  type RfqFormValidationKey,
} from "./form-schemas";
import type { QuoteDraft } from "./model";

const resolverOptions = {
  fields: {},
  shouldUseNativeValidation: false,
  criteriaMode: "firstError" as const,
};

const translator =
  (messages: Record<RfqFormValidationKey, string>) =>
  (key: RfqFormValidationKey) =>
    messages[key];

const locales = [
  ["English", enMessages.rfqs, translator(enMessages.rfqs)],
  ["Arabic", arMessages.rfqs, translator(arMessages.rfqs)],
] as const;

const futureDeadline = () =>
  new Date(Date.now() + 2 * 60 * 60 * 1000).toISOString();

const validQuote: QuoteDraft = {
  supplierQuoteReference: "",
  channel: "email",
  currency: "SAR",
  fxRate: "1",
  receivedOn: "2026-12-16",
  validUntil: "",
  creditDays: "30",
  advancePct: "0",
  transportAmount: "0",
  otherChargesAmount: "0",
  discountAmount: "0",
  minimumOrderAmount: "0",
  vatIncluded: false,
  detail: "",
  lines: [
    {
      rfqLineId: "line-1",
      quantity: "20",
      unitPrice: "2500",
      discountPct: "0",
      vatRatePct: "0",
      specMatch: "match",
      leadTimeDays: "5",
    },
  ],
};

describe("RFQ form validation schemas", () => {
  it.each(locales)(
    "shows localized create RFQ invitation errors before a purchase request loads (%s)",
    async (_label, messages, t) => {
      const resolver = zodResolver(
        createRfqSchema(t, {
          hasPurchaseRequest: false,
          selectedLines: [],
        }) as never,
      );
      const result = await resolver(
        {
          title: "   ",
          deadlineAt: futureDeadline(),
          needByDate: "",
          instructions: "",
          invitations: [{ supplierId: "", channel: "email" }],
        } as never,
        undefined,
        {
          ...resolverOptions,
          names: [
            "title",
            "deadlineAt",
            "needByDate",
            "instructions",
            "invitations.0.supplierId",
            "invitations.0.channel",
          ],
        },
      );
      const errors = result.errors as {
        title?: { message?: string };
        invitations?: { root?: { message?: string } };
      };

      expect(errors.title?.message).toBe(messages.validationTitle);
      expect(errors.invitations?.root?.message).toBe(
        messages.validationInvitations,
      );
      expect(fieldArrayErrorMessage(errors, "invitations")).toBe(
        messages.validationInvitations,
      );
    },
  );

  it.each(locales)(
    "shows localized quote header and line validation messages (%s)",
    async (_label, messages, t) => {
      const resolver = zodResolver(quoteSchema(t) as never);
      const validResult = await resolver(
        validQuote as never,
        undefined,
        resolverOptions,
      );
      expect(validResult.errors).toEqual({});

      const invalidResult = await resolver(
        {
          ...validQuote,
          currency: "US",
          fxRate: "0",
          lines: [
            {
              ...validQuote.lines[0]!,
              quantity: "0",
              unitPrice: "",
            },
          ],
        } as never,
        undefined,
        resolverOptions,
      );
      const errors = invalidResult.errors as {
        currency?: { message?: string };
        fxRate?: { message?: string };
        lines?: Array<
          Record<"quantity" | "unitPrice", { message?: string } | undefined>
        >;
      };
      const lineErrors = errors.lines?.[0];

      expect(errors.currency?.message).toBe(messages.validationCurrency);
      expect(errors.fxRate?.message).toBe(messages.validationFxRate);
      expect(lineErrors?.unitPrice?.message).toBe(
        messages.validationLineUnitPrice,
      );
      expect(lineErrors?.quantity?.message).toBe(
        messages.validationLineQuantity,
      );
    },
  );
});
