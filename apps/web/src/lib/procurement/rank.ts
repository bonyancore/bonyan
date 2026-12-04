export type MaterialKey = "cement" | "rebar" | "tiles";

export interface SupplierQuoteRaw {
  supplierId: number;
  unitPrice: number;
  leadDays: number;
  stock: number;
}

export interface MaterialSpec {
  key: MaterialKey;
  defaultQuantity: number;
  defaultNeedDays: number;
  defaultBudget: number;
  quotes: readonly SupplierQuoteRaw[];
}

export const MATERIALS: Record<MaterialKey, MaterialSpec> = {
  cement: {
    key: "cement",
    defaultQuantity: 200,
    defaultNeedDays: 5,
    defaultBudget: 760_000,
    quotes: [
      { supplierId: 0, unitPrice: 3520, leadDays: 2, stock: 600 },
      { supplierId: 1, unitPrice: 3380, leadDays: 4, stock: 400 },
      { supplierId: 2, unitPrice: 3450, leadDays: 3, stock: 150 },
      { supplierId: 3, unitPrice: 3300, leadDays: 7, stock: 1000 },
      { supplierId: 4, unitPrice: 3610, leadDays: 1, stock: 800 },
    ],
  },
  rebar: {
    key: "rebar",
    defaultQuantity: 40,
    defaultNeedDays: 6,
    defaultBudget: 1_700_000,
    quotes: [
      { supplierId: 0, unitPrice: 41200, leadDays: 3, stock: 120 },
      { supplierId: 1, unitPrice: 39800, leadDays: 5, stock: 60 },
      { supplierId: 2, unitPrice: 40300, leadDays: 2, stock: 30 },
      { supplierId: 3, unitPrice: 38900, leadDays: 9, stock: 200 },
      { supplierId: 4, unitPrice: 42100, leadDays: 1, stock: 150 },
    ],
  },
  tiles: {
    key: "tiles",
    defaultQuantity: 1200,
    defaultNeedDays: 10,
    defaultBudget: 300_000,
    quotes: [
      { supplierId: 0, unitPrice: 238, leadDays: 5, stock: 3000 },
      { supplierId: 1, unitPrice: 226, leadDays: 8, stock: 900 },
      { supplierId: 2, unitPrice: 241, leadDays: 3, stock: 5000 },
      { supplierId: 3, unitPrice: 219, leadDays: 12, stock: 8000 },
      { supplierId: 4, unitPrice: 252, leadDays: 2, stock: 2500 },
    ],
  },
};

export type QuoteViolation =
  | { type: "late"; daysLate: number }
  | { type: "overBudget"; overAmount: number }
  | { type: "stockShort" };

export interface RankedQuote {
  supplierId: number;
  unitPrice: number;
  leadDays: number;
  total: number;
  violations: QuoteViolation[];
  ok: boolean;
}

export function rankQuotes(
  material: MaterialKey,
  quantity: number,
  needDays: number,
  budgetCap: number,
): RankedQuote[] {
  const spec = MATERIALS[material];
  return spec.quotes
    .map((q) => {
      const total = q.unitPrice * quantity;
      const violations: QuoteViolation[] = [];
      if (q.leadDays > needDays) {
        violations.push({ type: "late", daysLate: q.leadDays - needDays });
      }
      if (total > budgetCap) {
        violations.push({ type: "overBudget", overAmount: total - budgetCap });
      }
      if (q.stock < quantity) {
        violations.push({ type: "stockShort" });
      }
      return {
        supplierId: q.supplierId,
        unitPrice: q.unitPrice,
        leadDays: q.leadDays,
        total,
        violations,
        ok: violations.length === 0,
      };
    })
    .sort((a, b) => {
      if (a.ok !== b.ok) return a.ok ? -1 : 1;
      if (!a.ok && a.violations.length !== b.violations.length) {
        return a.violations.length - b.violations.length;
      }
      return a.total - b.total || a.leadDays - b.leadDays;
    });
}
