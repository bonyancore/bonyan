import { RequirePermission } from "@/features/auth/guard";
import { CostLedgerView } from "@/features/cost-ledger/components/cost-ledger-view";

export const instant = false;

export default function CostLedgerPage() {
  return (
    <RequirePermission permission="cost.ledger.view">
      <CostLedgerView />
    </RequirePermission>
  );
}