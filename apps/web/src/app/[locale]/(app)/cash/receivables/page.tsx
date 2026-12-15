import { RequirePermission } from "@/features/auth/guard";
import { ReceivablesView } from "@/features/cash/components/receivables-view";

export const instant = false;

export default function CashReceivablesPage() {
  return (
    <RequirePermission permission="cash.receivable.view">
      <ReceivablesView />
    </RequirePermission>
  );
}