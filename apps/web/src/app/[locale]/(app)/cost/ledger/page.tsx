import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { CostLedgerView } from "@/features/cost-ledger/components/cost-ledger-view";

export const instant = false;

export default function CostLedgerPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cost.ledger.view">
        <CostLedgerView />
      </RequirePermission>
    </Suspense>
  );
}