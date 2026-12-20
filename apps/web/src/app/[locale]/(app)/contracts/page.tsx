import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ContractsManager } from "@/features/contracts/components/contracts-manager";

export const instant = false;

export default function ContractsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.contract.view">
        <ContractsManager />
      </RequirePermission>
    </Suspense>
  );
}