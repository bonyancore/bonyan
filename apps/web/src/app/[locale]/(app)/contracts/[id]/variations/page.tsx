import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { VariationOrdersManager } from "@/features/contracts/components/variation-orders-manager";

export const instant = false;

export default async function ContractVariationsPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.variation.view">
        <VariationOrdersManager contractId={id} />
      </RequirePermission>
    </Suspense>
  );
}
