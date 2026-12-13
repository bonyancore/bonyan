import { RequirePermission } from "@/features/auth/guard";
import { CostCodeDirectory } from "@/features/cost-codes/components/cost-code-directory";

export const instant = false;

export default function CostCodesPage() {
  return (
    <RequirePermission permission="core.cost_code.view">
      <CostCodeDirectory />
    </RequirePermission>
  );
}