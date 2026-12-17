import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { RfqsManager } from "@/features/rfqs/components/rfqs-manager";

export const instant = false;
export const metadata: Metadata = { title: "RFQs" };

export default function RfqsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="procurement.rfq.view">
        <RfqsManager />
      </RequirePermission>
    </Suspense>
  );
}
