import { RequirePermission } from "@/features/auth/guard";
import { CostPeriodsView } from "@/features/cost-periods/components/cost-periods-view";

export const instant = false;

export default function CostPeriodsPage() {
  return (
    <RequirePermission permission="cost.period.view">
      <CostPeriodsView />
    </RequirePermission>
  );
}