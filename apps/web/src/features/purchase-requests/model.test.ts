import { describe, expect, it } from "vitest";
import {
  canSubmitPurchaseRequest,
  hasAnyUnpricedLine,
  isOptionalNonNegativePrice,
  isPositiveQuantity,
  isValidDateOnly,
  purchaseRequestLineTotal,
  purchaseRequestStatusLabelKey,
  validateDraftLine,
  type DraftLine,
} from "./model";

const line = (overrides: Partial<DraftLine> = {}): DraftLine => ({
  workPackageId: "wp-1",
  costCodeId: "cc-1",
  itemDescription: "Cement bags",
  quantity: "10",
  unitCode: "bag",
  neededByDate: "2026-12-20",
  estimatedUnitPrice: "55",
  ...overrides,
});

describe("purchase request model", () => {
  it("accepts a complete line", () => {
    expect(validateDraftLine(line())).toEqual({});
  });

  it("requires work package, cost code, item, quantity, unit and date", () => {
    const errors = validateDraftLine(
      line({
        workPackageId: "",
        costCodeId: "",
        itemDescription: "ab",
        quantity: "0",
        unitCode: "",
        neededByDate: "not-a-date",
      }),
    );
    expect(errors).toEqual({
      workPackageId: "validationWorkPackage",
      costCodeId: "validationCostCode",
      itemDescription: "validationItem",
      quantity: "validationQuantity",
      unitCode: "validationUnit",
      neededByDate: "validationNeededBy",
    });
  });

  it("treats the estimated unit price as optional", () => {
    expect(validateDraftLine(line({ estimatedUnitPrice: "" }))).toEqual({});
    expect(validateDraftLine(line({ estimatedUnitPrice: "-1" }))).toEqual({
      estimatedUnitPrice: "validationPrice",
    });
  });

  it("validates quantities and prices", () => {
    expect(isPositiveQuantity("0.25")).toBe(true);
    expect(isPositiveQuantity("0")).toBe(false);
    expect(isPositiveQuantity("abc")).toBe(false);
    expect(isOptionalNonNegativePrice("")).toBe(true);
    expect(isOptionalNonNegativePrice("0")).toBe(true);
    expect(isOptionalNonNegativePrice("-0.01")).toBe(false);
    expect(isValidDateOnly("2026-12-20")).toBe(true);
    expect(isValidDateOnly("2026/12/20")).toBe(false);
  });

  it("allows submit only for drafts", () => {
    expect(canSubmitPurchaseRequest("draft")).toBe(true);
    expect(canSubmitPurchaseRequest("submitted")).toBe(false);
    expect(canSubmitPurchaseRequest("approved")).toBe(false);
  });

  it("maps backend snake_case statuses to label keys", () => {
    expect(purchaseRequestStatusLabelKey("partly_delivered")).toBe("statusPartlyDelivered");
    expect(purchaseRequestStatusLabelKey("unknown")).toBe("statusDraft");
  });

  it("calculates line totals only when a price is present", () => {
    expect(purchaseRequestLineTotal({ quantity: 10, estimatedUnitPrice: 55 })).toBe(550);
    expect(purchaseRequestLineTotal({ quantity: 10, estimatedUnitPrice: null })).toBeNull();
    expect(hasAnyUnpricedLine([{ estimatedUnitPrice: 55 }, { estimatedUnitPrice: null }])).toBe(true);
    expect(hasAnyUnpricedLine([{ estimatedUnitPrice: 55 }])).toBe(false);
  });
});
