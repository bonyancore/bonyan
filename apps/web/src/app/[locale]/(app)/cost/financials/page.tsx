import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { CostFinancialsView } from "@/features/cost-financials/components/cost-financials-view";

export const instant = false;
export const metadata: Metadata = { title: "Cost Financials" };

export default function CostFinancialsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cost.ledger.view">
        <CostFinancialsView />
      </RequirePermission>
    </Suspense>
  );
}
