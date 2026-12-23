import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { VariationOrderDetail } from "@/features/contracts/components/variation-order-detail";

export const instant = false;

export default async function VariationOrderPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.variation.view">
        <VariationOrderDetail id={id} />
      </RequirePermission>
    </Suspense>
  );
}
