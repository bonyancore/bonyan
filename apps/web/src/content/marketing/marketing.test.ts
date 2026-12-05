import { describe, expect, it } from "vitest";
import { marketingAr } from "./ar";
import { marketingEn } from "./en";

describe("marketing content parity (en vs ar)", () => {
  it("has identical navigation items and IDs", () => {
    expect(marketingEn.nav.items.map((i) => i.id)).toEqual(
      marketingAr.nav.items.map((i) => i.id),
    );
    for (const item of [...marketingEn.nav.items, ...marketingAr.nav.items]) {
      expect(item.label.trim().length).toBeGreaterThan(0);
    }
  });

  it("has matching hotspots, clashes, audience, and layers", () => {
    expect(marketingEn.hero.hotspots.map((h) => h.id)).toEqual(
      marketingAr.hero.hotspots.map((h) => h.id),
    );
    expect(marketingEn.problem.clashes.map((c) => c.id)).toEqual(
      marketingAr.problem.clashes.map((c) => c.id),
    );
    expect(marketingEn.audience.items.length).toBe(marketingAr.audience.items.length);
    expect(marketingEn.system.layers.map((l) => l.st)).toEqual(
      marketingAr.system.layers.map((l) => l.st),
    );
  });

  it("has matching loop stages, quotes, and ledger values", () => {
    expect(marketingEn.loop.stages.length).toBe(9);
    expect(marketingAr.loop.stages.length).toBe(9);
    expect(marketingEn.loop.quotes.length).toBe(marketingAr.loop.quotes.length);
    expect(marketingEn.loop.ledgerKeys.map((k) => k.key)).toEqual(
      marketingAr.loop.ledgerKeys.map((k) => k.key),
    );

    marketingEn.loop.stages.forEach((enStage, i) => {
      const arStage = marketingAr.loop.stages[i];
      expect(enStage.st).toBe(arStage.st);
      expect(enStage.record).toBe(arStage.record);
      expect(enStage.ledger).toEqual(arStage.ledger);
      expect(Boolean(enStage.quotes)).toBe(Boolean(arStage.quotes));
      expect(Boolean(enStage.cash)).toBe(Boolean(arStage.cash));
    });
  });

  it("has matching product views, roles, comparison, and status register", () => {
    expect(marketingEn.product.views.map((v) => v.id)).toEqual(
      marketingAr.product.views.map((v) => v.id),
    );
    marketingEn.product.views.forEach((enView, i) => {
      const arView = marketingAr.product.views[i];
      expect(enView.tiles?.map((t) => t.value)).toEqual(arView.tiles?.map((t) => t.value));
      expect(enView.bars?.map((b) => b.value)).toEqual(arView.bars?.map((b) => b.value));
    });

    expect(marketingEn.roles.items.map((r) => r.id)).toEqual(
      marketingAr.roles.items.map((r) => r.id),
    );
    expect(marketingEn.difference.us.statuses).toEqual(marketingAr.difference.us.statuses);
    expect(marketingEn.status.register.map((r) => r.status)).toEqual(
      marketingAr.status.register.map((r) => r.status),
    );
    expect(marketingEn.next.steps.length).toBe(marketingAr.next.steps.length);
  });
});

describe("money loop ledger values and truthful status", () => {
  it("tracks committed -> accrued -> invoiced -> receivable/retention without adding states", () => {
    const stages = marketingEn.loop.stages;
    // Steps 1-3: 0
    expect(stages[0].ledger.committed).toBe(0);
    expect(stages[1].ledger.committed).toBe(0);
    expect(stages[2].ledger.committed).toBe(0);

    // Step 4: PO-0402 commits 45,000
    expect(stages[3].ledger).toEqual({
      committed: 45000,
      accrued: 0,
      invoiced: 0,
      paid: 0,
      receivable: 0,
      retention: 0,
    });

    // Step 5-6: GRN-0951 receives 44,100; 900 stays committed
    expect(stages[4].ledger).toEqual({
      committed: 900,
      accrued: 44100,
      invoiced: 0,
      paid: 0,
      receivable: 0,
      retention: 0,
    });
    expect(stages[5].ledger).toEqual(stages[4].ledger);

    // Step 7: INV-3308 moves accrued to invoiced
    expect(stages[6].ledger).toEqual({
      committed: 900,
      accrued: 0,
      invoiced: 44100,
      paid: 0,
      receivable: 0,
      retention: 0,
    });

    // Step 8-9: IPC-07 adds receivable 1,792,650 and retention 92,500
    expect(stages[7].ledger).toEqual({
      committed: 900,
      accrued: 0,
      invoiced: 44100,
      paid: 0,
      receivable: 1792650,
      retention: 92500,
    });
    expect(stages[8].ledger).toEqual(stages[7].ledger);
  });

  it("reflects built site-request APIs in stage, comparison bar, and status register", () => {
    expect(marketingEn.loop.stages[0].st).toBe("built");
    expect(marketingEn.difference.us.statuses[0]).toBe("built");
    expect(
      marketingEn.status.register.some(
        (r) => r.status === "built" && r.text.toLowerCase().includes("site request"),
      ),
    ).toBe(true);
  });
});
