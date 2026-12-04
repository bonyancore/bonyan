import { describe, expect, it } from "vitest";
import { rankQuotes } from "./rank";

describe("procurement rankQuotes", () => {
  it("ranks ok quotes before violating quotes, sorted by lowest total then fastest", () => {
    const ranked = rankQuotes("cement", 200, 5, 760_000);
    // Supplier 1 (3380*200 = 676k, 4d, stock 400) is ok and cheapest
    expect(ranked[0].supplierId).toBe(1);
    expect(ranked[0].ok).toBe(true);
    expect(ranked[0].total).toBe(676_000);

    // Supplier 0 (3520*200 = 704k) and 4 (3610*200 = 722k) are also ok
    expect(ranked[1].ok).toBe(true);
    expect(ranked[2].ok).toBe(true);

    // Suppliers 2 (stock short) and 3 (late) have 1 violation each
    expect(ranked[3].ok).toBe(false);
    expect(ranked[4].ok).toBe(false);
  });

  it("places fewer violations first when no quote is ok", () => {
    const ranked = rankQuotes("cement", 200, 1, 500_000);
    expect(ranked.every((q) => !q.ok)).toBe(true);
    for (let i = 1; i < ranked.length; i++) {
      expect(ranked[i].violations.length).toBeGreaterThanOrEqual(
        ranked[i - 1].violations.length,
      );
    }
  });
});
