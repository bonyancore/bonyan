import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { BudgetsView } from "@/features/budgets/components/budgets-view";

export const instant = false;
export default function BudgetsPage() {
  return (
    <RequirePermission permission="cost.budget.view">
      <Suspense fallback={null}>
        <BudgetsView />
      </Suspense>
    </RequirePermission>
  );
}
