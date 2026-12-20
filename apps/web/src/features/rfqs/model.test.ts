import { describe, expect, it } from "vitest";
import type { RfqDetails } from "./api";
import {
  canAwardRfq,
  canCancelRfq,
  canCaptureQuote,
  canCloseRfq,
  canFreezeComparison,
  canInviteRfq,
  canSendRfq,
  defaultQuoteDraft,
  exclusionLabelKey,
  hasQuoteErrors,
  validateCreateRfq,
  validateQuoteDraft,
} from "./model";

const baseRfq: RfqDetails = {
  id: "rfq-1",
  rfqNumber: "RFQ-001",
  projectId: "proj-1",
  title: "Steel rebar",
  status: "draft",
  deadlineAt: "2026-12-30T12:00:00Z",
  needByDate: null,
  instructions: null,
  sentAt: null,
  closedAt: null,
  awardedAt: null,
  awardedBy: null,
  awardReason: null,
  awardOverrideReason: null,
  rowVersion: 1,
  lines: [
    {
      id: "line-1",
      purchaseRequestLineId: "req-line-1",
      workPackageId: "wp-1",
      costCodeId: "cc-1",
      materialId: null,
      description: "Rebar 16mm",
      quantity: 10,
      unitCode: "TON",
    },
  ],
  invitations: [],
  quotes: [],
  comparison: [],
  purchaseOrderId: null,
};

describe("rfqs/model", () => {
  it("enforces lifecycle state gates", () => {
    expect(canInviteRfq("draft")).toBe(true);
    expect(canInviteRfq("sent")).toBe(false);
    expect(canSendRfq("draft")).toBe(true);
    expect(canSendRfq("closed")).toBe(false);
    expect(canCaptureQuote("sent")).toBe(true);
    expect(canCaptureQuote("closed")).toBe(true);
    expect(canCaptureQuote("draft")).toBe(false);
    expect(canCloseRfq("sent")).toBe(true);
    expect(canCloseRfq("closed")).toBe(false);
    expect(canCancelRfq("awarded")).toBe(false);
    expect(canCancelRfq("closed")).toBe(true);
  });

  it("gates freeze comparison and award on closed status, quotes, and frozen rows", () => {
    expect(canFreezeComparison(baseRfq)).toBe(false);
    expect(
      canFreezeComparison({
        ...baseRfq,
        status: "closed",
        quotes: [
          {
            id: "q-1",
            supplierId: "sup-1",
            quoteNumber: "Q-1",
            supplierQuoteReference: null,
            revisionNo: 1,
            supersedesId: null,
            isCurrent: true,
            status: "received",
            channel: "email",
            currency: "SAR",
            fxRate: 1,
            receivedOn: "2026-12-16",
            validUntil: null,
            creditDays: 0,
            advancePct: 0,
            isLate: false,
            lines: [],
          },
        ],
      }),
    ).toBe(true);

    expect(canAwardRfq({ status: "closed", comparison: [] })).toBe(false);
    expect(
      canAwardRfq({
        status: "closed",
        comparison: [
          {
            quoteId: "q-1",
            rowNo: 1,
            landedAmount: 1000,
            creditValueAmount: 0,
            advanceCostAmount: 0,
            effectiveAmount: 1000,
            leadTimeDays: 5,
            reliabilityScore: 90,
            costScore: 100,
            leadTimeScore: 90,
            totalScore: 95,
            rank: 1,
            exclusionReason: null,
            priceAboveRecent: false,
          },
        ],
      }),
    ).toBe(true);
  });

  it("validates create RFQ input", () => {
    const now = new Date("2026-12-16T10:00:00Z");
    const bad = validateCreateRfq({
      title: "  ",
      deadlineAt: "2026-12-16T10:30:00Z",
      selectedLines: [],
      invitations: [{ supplierId: "s1" }, { supplierId: "s1" }],
      now,
    });
    expect(bad.title).toBe("validationTitle");
    expect(bad.deadlineAt).toBe("validationDeadline");
    expect(bad.lines).toBe("validationLines");
    expect(bad.invitations).toBe("validationInvitations");

    const ok = validateCreateRfq({
      title: "Rebar RFQ",
      deadlineAt: "2026-12-17T10:00:00Z",
      selectedLines: [{ purchaseRequestLineId: "req-line-1", quantity: "5" }],
      invitations: [{ supplierId: "s1" }],
      now,
    });
    expect(ok).toEqual({});
  });

  it("validates quote draft header and lines", () => {
    const draft = defaultQuoteDraft(baseRfq);
    expect(hasQuoteErrors(validateQuoteDraft(draft))).toBe(true);

    draft.lines[0]!.unitPrice = "2500";
    expect(hasQuoteErrors(validateQuoteDraft(draft))).toBe(false);
  });

  it("maps known exclusion reasons", () => {
    expect(exclusionLabelKey("late")).toBe("exclusionLate");
    expect(exclusionLabelKey("unknown_reason")).toBeNull();
  });
});
