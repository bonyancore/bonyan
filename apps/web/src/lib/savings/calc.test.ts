import { describe, expect, it } from "vitest";
import { DEFAULT_SAVINGS_INPUT, calculateSavings } from "./calc";

describe("calculateSavings", () => {
  it("matches the prototype formulas for default values", () => {
    const out = calculateSavings(DEFAULT_SAVINGS_INPUT);
    // 60 * (90 - 10) / 60 = 80 hours/month
    expect(out.hoursBackPerMonth).toBe(80);
    // 80 * 12 * 120 = 115,200
    expect(out.labourSavedPerYear).toBe(115_200);
    // 3,000,000 * 12 * 3 / 100 = 1,080,000
    expect(out.materialSavedPerYear).toBe(1_080_000);
    expect(out.totalPerYear).toBe(1_195_200);
  });

  it("clamps hoursBackPerMonth to 0 when Connect takes longer", () => {
    const out = calculateSavings({
      ...DEFAULT_SAVINGS_INPUT,
      minutesToday: 5,
      minutesWithConnect: 15,
    });
    expect(out.hoursBackPerMonth).toBe(0);
    expect(out.labourSavedPerYear).toBe(0);
  });
});
