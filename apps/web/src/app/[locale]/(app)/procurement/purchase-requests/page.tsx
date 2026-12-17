import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PurchaseRequestsManager } from "@/features/purchase-requests/components/purchase-requests-manager";

export const instant = false;

export default function PurchaseRequestsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="procurement.purchase_request.view">
        <PurchaseRequestsManager />
      </RequirePermission>
    </Suspense>
  );
}
