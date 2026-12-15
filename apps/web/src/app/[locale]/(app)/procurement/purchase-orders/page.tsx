import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PurchaseOrdersManager } from "@/features/purchase-orders/components/purchase-orders-manager";

export const instant = false;

export default function PurchaseOrdersPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="procurement.purchase_order.view">
        <PurchaseOrdersManager />
      </RequirePermission>
    </Suspense>
  );
}
