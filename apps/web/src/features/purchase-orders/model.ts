import type { PurchaseOrder, PurchaseOrderVersion } from "./api";
import { PO_STATUSES, type PoStatus } from "./status";

export function etagFor(rowVersion: number): string {
  return `"${rowVersion}"`;
}

export function currentVersion(po: PurchaseOrder): PurchaseOrderVersion | undefined {
  return po.versions.find((v) => v.versionNo === po.currentVersionNo);
}

export function pendingVersion(po: PurchaseOrder): PurchaseOrderVersion | undefined {
  return po.pendingVersionNo != null
    ? po.versions.find((v) => v.versionNo === po.pendingVersionNo)
    : undefined;
}

export function canSubmit(po: Pick<PurchaseOrder, "status">): boolean {
  return po.status === "draft";
}

export function canIssue(po: Pick<PurchaseOrder, "status">): boolean {
  return po.status === "approved";
}

export function canCancel(po: Pick<PurchaseOrder, "status">): boolean {
  return (
    po.status === "draft" ||
    po.status === "pending_approval" ||
    po.status === "approved" ||
    po.status === "issued"
  );
}

export function canAmend(po: Pick<PurchaseOrder, "status" | "pendingVersionNo">): boolean {
  return po.status === "issued" && po.pendingVersionNo == null;
}

export function canReplaceAmendment(po: PurchaseOrder): boolean {
  const pending = pendingVersion(po);
  return Boolean(pending && pending.status === "draft");
}

/** Counts every status, including zero for statuses with no orders. */
export function statusCounts(orders: readonly PurchaseOrder[]): Record<PoStatus, number> {
  const counts = Object.fromEntries(PO_STATUSES.map((status) => [status, 0])) as Record<PoStatus, number>;
  for (const order of orders) {
    if (order.status in counts) {
      counts[order.status as PoStatus] += 1;
    }
  }
  return counts;
}

/** Sum of the current version totals. Returns null when no version exposes a total. */
export function committedTotal(orders: readonly PurchaseOrder[]): { total: number; currency: string } | null {
  let total = 0;
  let currency = "";
  let found = false;
  for (const order of orders) {
    const version = currentVersion(order);
    if (!version || !Number.isFinite(version.totalAmount)) {
      continue;
    }
    total += version.totalAmount;
    if (!currency) {
      currency = version.currency;
    }
    found = true;
  }
  return found ? { total, currency } : null;
}
