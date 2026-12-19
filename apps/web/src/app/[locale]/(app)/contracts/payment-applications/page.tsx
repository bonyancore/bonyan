import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PaymentApplicationsManager } from "@/features/contracts/components/payment-applications-manager";

export const instant = false;

export default function PaymentApplicationsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.payment_application.view">
        <PaymentApplicationsManager />
      </RequirePermission>
    </Suspense>
  );
}
