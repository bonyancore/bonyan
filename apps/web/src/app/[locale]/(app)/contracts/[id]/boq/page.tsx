import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { BoqManager } from "@/features/contracts/components/boq-manager";

export const instant = false;

export default async function ContractBoqPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.boq.view">
        <BoqManager contractId={id} />
      </RequirePermission>
    </Suspense>
  );
}