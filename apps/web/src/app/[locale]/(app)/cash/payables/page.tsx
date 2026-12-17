import { RequirePermission } from "@/features/auth/guard";
import { PayablesView } from "@/features/cash/components/payables-view";

export const instant = false;

export default function CashPayablesPage() {
  return (
    <RequirePermission permission="cash.payable.view">
      <PayablesView />
    </RequirePermission>
  );
}