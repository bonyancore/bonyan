import { describe, expect, it } from "vitest";
import type { SiteRequestLine } from "./api";
import {
  canCancel,
  canDecide,
  canSubmit,
  countByStatus,
  etagFor,
  hasUnpricedLines,
  lineTotal,
  requestTotal,
  toDateOnly,
} from "./model";

const line = (overrides: Partial<SiteRequestLine> = {}): SiteRequestLine => ({
  id: "line-1",
  lineNo: 1,
  costCodeId: "cc-1",
  materialId: null,
  itemDescription: "Cement bags",
  quantity: 10,
  unitCode: "bag",
  neededByDate: "2026-12-20",
  estimatedUnitPrice: 55,
  ...overrides,
});

describe("site request model", () => {
  it("allows submit only from draft or returned", () => {
    expect(canSubmit({ status: "draft" })).toBe(true);
    expect(canSubmit({ status: "returned" })).toBe(true);
    expect(canSubmit({ status: "submitted" })).toBe(false);
    expect(canSubmit({ status: "confirmed" })).toBe(false);
    expect(canSubmit({ status: "rejected" })).toBe(false);
    expect(canSubmit({ status: "cancelled" })).toBe(false);
  });

  it("allows cancel from draft, submitted and returned only", () => {
    expect(canCancel({ status: "draft" })).toBe(true);
    expect(canCancel({ status: "submitted" })).toBe(true);
    expect(canCancel({ status: "returned" })).toBe(true);
    expect(canCancel({ status: "confirmed" })).toBe(false);
    expect(canCancel({ status: "rejected" })).toBe(false);
    expect(canCancel({ status: "cancelled" })).toBe(false);
  });

  it("allows a decision only on a submitted request", () => {
    expect(canDecide({ status: "submitted" })).toBe(true);
    expect(canDecide({ status: "draft" })).toBe(false);
    expect(canDecide({ status: "confirmed" })).toBe(false);
  });

  it("formats the ETag from the row version", () => {
    expect(etagFor(7)).toBe('"7"');
  });

  it("computes line totals and returns null when pricing is withheld", () => {
    expect(lineTotal({ quantity: 3, estimatedUnitPrice: 12.5 })).toBe(37.5);
    expect(lineTotal({ quantity: 3, estimatedUnitPrice: null })).toBeNull();
    expect(lineTotal({ quantity: 3 })).toBeNull();
  });

  it("sums priced lines and flags partial pricing", () => {
    const priced = [line(), line({ id: "l2", quantity: 2, estimatedUnitPrice: 100 })];
    expect(requestTotal(priced)).toBe(750);
    expect(hasUnpricedLines(priced)).toBe(false);

    const partial = [line(), line({ id: "l2", estimatedUnitPrice: null })];
    expect(requestTotal(partial)).toBe(550);
    expect(hasUnpricedLines(partial)).toBe(true);
  });

  it("returns null rather than zero when no line exposes pricing", () => {
    const hidden = [line({ estimatedUnitPrice: null }), line({ id: "l2", estimatedUnitPrice: null })];
    expect(requestTotal(hidden)).toBeNull();
    expect(hasUnpricedLines(hidden)).toBe(true);
  });

  it("counts requests by status", () => {
    const counts = countByStatus([
      { status: "draft" },
      { status: "draft" },
      { status: "submitted" },
    ] as never);
    expect(counts).toEqual({ draft: 2, submitted: 1 });
  });

  it("formats a local date as DateOnly", () => {
    expect(toDateOnly(new Date(2026, 11, 5))).toBe("2026-12-05");
    expect(toDateOnly(new Date(2026, 0, 9))).toBe("2026-01-09");
  });
});
